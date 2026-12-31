namespace AStudio;

internal enum EditTool { Select, Place, Box, Width, Erase }
internal readonly record struct ChartPoint(long Tick,int Lane);
internal readonly record struct Chord(string Main,bool Ctrl=false,bool Shift=false,bool Alt=false)
{
    internal void Validate(){
        bool known=Main is {Length:1} && Main[0] is >= 'A' and <= 'Z'
            || Main is {Length:2} && Main[0]=='D' && Main[1] is >= '0' and <= '9'
            || Main is "Left" or "Right" or "Up" or "Down" or "Delete" or "Space" or "Back" or "Home" or "End"
               or "PageUp" or "PageDown" or "Enter" or "F10" or "F11" or "F12";
        if(!known || Alt && (Main is "Space" or "Enter" or "Left" or "Right" || Main=="Delete"&&Ctrl))
            throw new ChartEditException("RESERVED","主键无效或已为系统、输入法和窗口保留");
        if(Main=="Space" && (Ctrl||Shift))
            throw new ChartEditException("IME","组合键可能与输入法切换冲突，实验配置不占用此键");
    }
}

// In-memory draft. No access to the signed application's per-user settings.
// The host supplies occupied strokes from the active view/navigation profile.
internal sealed class EditBindings
{
    static readonly ImmutableDictionary<string,Chord?> defaults=new Dictionary<string,Chord?>{
        ["transport.return"]=new Chord("Space"),["transport.pause"]=new Chord("Q"),
        ["tools.select"]=new Chord("D1"),["tools.place"]=new Chord("D2"),["selection.box"]=new Chord("D3"),
        ["tools.width"]=new Chord("D4"),["tools.erase"]=new Chord("D5"),
        ["history.undo"]=new Chord("Z",Ctrl:true),["history.redo"]=new Chord("Y",Ctrl:true),
        ["selection.copy"]=new Chord("C",Ctrl:true),["selection.paste"]=new Chord("V",Ctrl:true),
        ["selection.delete"]=new Chord("Delete"),["selection.mirror"]=null,["selection.clear"]=null,
        ["nudge.left"]=new Chord("Left",Ctrl:true),["nudge.right"]=new Chord("Right",Ctrl:true),
        ["nudge.up"]=new Chord("Up",Ctrl:true),["nudge.down"]=new Chord("Down",Ctrl:true)
    }.ToImmutableDictionary();
    static readonly Chord[] standard=[
        new("R"),new("V"),new("B"),new("P"),new("G"),new("O",Ctrl:true),
        new("S",Ctrl:true),new("S",Ctrl:true,Shift:true),new("Home"),new("End"),new("PageDown"),new("PageUp"),
        new("Left"),new("Right"),new("Up"),new("Down")];
    readonly ImmutableHashSet<Chord> occupied;
    ImmutableDictionary<string,Chord?> keys=defaults;
    internal EditBindings(IEnumerable<Chord>? host=null,IEnumerable<KeyValuePair<string,Chord?>>? initial=null){
        occupied=standard.Concat(host??[]).ToImmutableHashSet();
        if(initial!=null){
            // Validate the final key map as one unit. A locally unbound default
            // may have been taken by the host since the last session.
            var actual=ImmutableDictionary.CreateBuilder<string,Chord?>(StringComparer.Ordinal);
            foreach(var (name,chord) in initial){
                if(string.IsNullOrEmpty(name)||!defaults.ContainsKey(name)||actual.ContainsKey(name))
                    throw new ChartEditException("ACTION","键位配置含有未知或重复动作");
                actual.Add(name,chord);
            }
            if(actual.Count!=defaults.Count)throw new ChartEditException("ACTION","键位配置缺少动作");
            keys=actual.ToImmutable();
        }
        Validate(keys);
    }
    internal ImmutableDictionary<string,Chord?> Snapshot=>keys;
    void Validate(ImmutableDictionary<string,Chord?> draft){
        Dictionary<Chord,string> byKey=[];
        foreach(var (name,value) in draft){
            if(!defaults.ContainsKey(name))throw new ChartEditException("ACTION","未注册动作 "+name);
            if(value is not {} chord)continue;
            chord.Validate();
            if(occupied.Contains(chord))throw new ChartEditException("CONFLICT",name+" 与宿主命令冲突");
            if(!byKey.TryAdd(chord,name))throw new ChartEditException("CONFLICT",name+" 与 "+byKey[chord]+" 冲突");
        }
    }
    internal void Change(string id,Chord? chord,bool replace=false){
        var draft=keys;
        if(replace && chord.HasValue)
            foreach(var pair in keys.Where(a=>a.Value==chord))draft=draft.SetItem(pair.Key,null);
        draft=draft.SetItem(id,chord);
        Validate(draft);
        keys=draft;
    }
    internal void Reset(){Validate(defaults);keys=defaults;}
    internal string? Lookup(Chord chord)=>keys.FirstOrDefault(a=>a.Value==chord).Key;
}

// Dispatch on one input queue. Tokens returned at pointer down identify the
// gesture, independent of native pointer IDs that can be recycled by the host.
internal sealed partial class InputRouter
{
    sealed record Gesture(long Token,RevisionKey Key,ChartPoint Origin,Item? Hit,EditTool Tool,bool Append,
        ImmutableArray<int> Selected,Viewport? Pane=null,double PointerTick=0,double PointerY=0,double Tolerance=7,bool Refine=false,int Edge=0,double PressX=0);
    sealed record Repeat(Chord Owner,RevisionKey Key,Request Step,int Count,ImmutableArray<int> Selected,
        ImmutableArray<Change> Preview);

    readonly Document doc;
    readonly EditBindings bindings;
    readonly Dictionary<string,long> held=new(StringComparer.Ordinal);
    // A stale release can be delivered to a replacement router after switching
    // difficulty. Tokens must not restart at 1 on a newly created canvas.
    static long sequence;
    Gesture? active;
    Repeat? repeat;
    EditMode mode=EditMode.Canvas;
    Variant brush=Variant.ExUp;
    int width=4,divisions;
    (double Tick,int Lane)? cursor;

    internal InputRouter(Document document,IEnumerable<Chord>? host=null):this(document,host,null){}
    InputRouter(Document document,IEnumerable<Chord>? host,IEnumerable<KeyValuePair<string,Chord?>>? initial){
        doc=document;Control=new(doc);bindings=new(host,initial);
    }
    internal static InputRouter WithBindings(Document document,IEnumerable<Chord>? host,
        IEnumerable<KeyValuePair<string,Chord?>> initial)=>
        new(document,host,initial??throw new ArgumentNullException(nameof(initial)));
    internal Controller Control {get;}
    internal EditTool Tool {get;private set;}
    internal ImmutableDictionary<string,Chord?> Keys=>bindings.Snapshot;
    internal bool Captured=>active!=null || repeat!=null;
    // A held pointer may cross an occupied lane. It owns no committable
    // preview there, but keeps the original grab and selection until release.
    internal string? DragBlockReason {get;private set;}
    internal void Configure(Variant kind,int span,int steps){
        new Shape(kind,0,0,span).Validate();
        if(steps<0)throw new ChartEditException("BOUNDS","网格细分不能小于零");
        if(kind==Variant.Flick)throw new ChartEditException("N_CREATE","禁止放置 FLICK N");
        if(kind is Variant.FlickLeft or Variant.FlickRight)throw new ChartEditException("FLICK_STEPS","请先放置 FlickAuto 再改向");
        Cancel();brush=kind;width=span;divisions=steps;
    }
    internal void Bind(string id,Chord? chord,bool replace=false){
        bindings.Change(id,chord,replace);Cancel();held.Clear();
    }
    internal void Defaults(){bindings.Reset();Cancel();held.Clear();}
    internal void Context(EditMode next){
        Cancel();held.Clear();cursor=null;mode=next;Control.Context(next);
    }
    internal void Cancel(){repeat=null;active=null;DragBlockReason=null;Control.Cancel();}
    internal void LoseCapture(long token){if(active?.Token==token)Cancel();}
    static void Valid(ChartPoint p){
        if(p.Tick is <0 or >1_000_000_000 || p.Lane is <0 or >=16)
            throw new ChartEditException("BOUNDS","指针超出可编辑范围");
    }
    internal void ClearAnchor()=>cursor=null;
    internal void Anchor(ChartPoint p){Valid(p);cursor=(p.Tick,p.Lane);}
    // The desktop can zoom or change its snap setting after the anchor was
    // chosen. Read its current bounds at preview and commit time.
    internal Func<(double Origin,double Far)>? PasteWindow {get;set;}
    static long VisibleTick(long tick,double origin,double far){
        if(!double.IsFinite(origin)||!double.IsFinite(far)||tick<origin||tick>far)
            throw new ChartEditException("OFFSCREEN",$"目标位置 tick {tick} 在视野外。请缩小视图或重新定位");
        return tick;
    }
    internal Func<bool>? ReadingHistory {get;set;}
    internal Func<ChartPoint?>? ExactPastePin {get;set;}
    internal string? LastPaste {get;private set;}
    Request PasteRequest(double cursorTick,int lane){
        var pin=ExactPastePin?.Invoke();
        if(pin is {} p&&(p.Tick!=cursorTick||p.Lane!=lane))
            throw new ChartEditException("STALE","粘贴锚点已变化，请重新定位");
        long tick=pin?.Tick??doc.Snap(cursorTick,divisions);
        if(PasteWindow?.Invoke() is {} bounds)VisibleTick(tick,bounds.Origin,bounds.Far);
        return new Request(EditKind.Paste,tick,lane){AlignOrigin=pin!=null};
    }

    Request? Map(string id)=>id switch {
        "history.undo"=>new(EditKind.Undo),"history.redo"=>new(EditKind.Redo),
        "selection.delete"=>new(EditKind.Delete),"selection.mirror"=>new(EditKind.Mirror),
        "selection.copy"=>new(EditKind.Copy),
        "selection.paste" when cursor is {} p=>PasteRequest(p.Tick,p.Lane),
        "nudge.left"=>new(EditKind.Move,Lanes:-1),"nudge.right"=>new(EditKind.Move,Lanes:1),
        "nudge.up"=>new(EditKind.Move,Ticks:1),"nudge.down"=>new(EditKind.Move,Ticks:-1),
        _=>null
    };
    static EditTool? ToolFor(string id)=>id switch{
        "tools.select"=>EditTool.Select, "tools.place"=>EditTool.Place, "tools.width"=>EditTool.Width,
        "tools.erase"=>EditTool.Erase,"selection.box"=>EditTool.Box,_=>null
    };
    internal Availability Status(RevisionKey key,string id){
        if(mode!=EditMode.Canvas)return new(false,"FOCUS","焦点不属于正交编辑区");
        var frame=doc.View;
        if(key!=frame.Key)return new(false,"STALE","界面需要刷新");
        if(Captured)return new(false,"CAPTURE","已有未提交的手势");
        if(id is not ("selection.clear" or "history.undo" or "history.redo")&&
           !id.StartsWith("tools.",StringComparison.Ordinal)&&id!="selection.box"&&ReadingHistory?.Invoke()==true)
            return new(false,"GUIDE","正在查看历史。请先按 Esc 返回，或点击画布退出查看。");
        if(id=="tools.place"&&!frame.NativeLayers&&brush is Variant.Tap or Variant.AirUC){
            var denied=LaneClaims.LayerDenied();
            return new(false,denied.Code,denied.Message);
        }
        if(id=="tools.place"&&Controller.AppendError(frame) is {} code)
            return new(false,code,code=="NO_EOL"?"末条记录没有可沿用的换行":"文本谱已无独立短键可确定尾列");
        if(ToolFor(id)!=null||id=="selection.clear")return new(true,"OK","");
        if(id=="selection.paste"&&cursor==null)return new(false,"ANCHOR","缺少粘贴锚点");
        try{return Map(id) is {} r?Control.Can(key,r):new(false,"ACTION","未注册动作");}
        catch(ChartEditException ex){return new(false,ex.Code,ex.Message);}
    }
    internal bool Button(RevisionKey key,string id)=>Invoke(key,id,null);
    bool Invoke(RevisionKey key,string id,Chord? owner){
        if(!Status(key,id).Enabled)return false;
        if(ToolFor(id) is {} next){Control.DiscardPattern();Tool=next;return true;}
        if(id=="selection.clear"){Control.Clear();return true;}
        var request=Map(id)!;
        if(owner is {} stroke && request.Action==EditKind.Move){
            Control.PreviewAt(key,request);
            repeat=new(stroke,key,request,1,Control.Selection,Control.Preview);
        }else{
            Control.Execute(key,request);
            if(request.Action==EditKind.Paste)
                LastPaste=$"已粘贴 · {(request.AlignOrigin?"最早时刻及最左轨":"首选键")}对齐 tick {request.Ticks} · X {request.Lanes:D2}";
        }
        return true;
    }
    // The legacy overloads are for strictly synchronous input only. For queued
    // events carry the issued token through repeat and key-up, across focus changes.
    internal bool KeyDown(RevisionKey key,Chord chord,bool isRepeat=false)=>Press(key,chord,0,isRepeat);
    internal bool KeyDown(RevisionKey key,Chord chord,out long token){
        token=Interlocked.Increment(ref sequence);
        return Press(key,chord,token,false);
    }
    internal bool KeyRepeat(RevisionKey key,Chord chord,long token)=>token>0&&Press(key,chord,token,true);
    bool Press(RevisionKey key,Chord chord,long token,bool isRepeat){
        if(mode!=EditMode.Canvas)return false;
        if(!isRepeat&&key!=doc.View.Key)return false;
        if(chord.Main=="Escape"){
            if(isRepeat||!Captured)return false;
            Cancel();return true;
        }
        if(isRepeat){
            if(repeat is not {} n || n.Owner!=chord || !held.TryGetValue(chord.Main,out var owner)||owner!=token)return false;
            if(key!=n.Key||!OwnsPreview(n)){Cancel();return false;}
            try{
                int count=checked(n.Count+1);
                var next=n.Step with {Ticks=checked(count*n.Step.Ticks),Lanes=checked(count*n.Step.Lanes)};
                Control.PreviewAt(key,next);
                repeat=n with {Count=count,Preview=Control.Preview};
                return true;
            }catch{Cancel();throw;}
        }
        // Inactive gestures go to the host, which may also consume their key-up.
        if(string.IsNullOrEmpty(chord.Main)||held.ContainsKey(chord.Main)||bindings.Lookup(chord) is not {} id
            ||!Invoke(key,id,chord))return false;
        held.Add(chord.Main,token);
        return true;
    }
    bool OwnsPreview(Repeat n)=>mode==EditMode.Canvas&&n.Key==doc.View.Key&&
        n.Selected.SequenceEqual(Control.Selection)&&!n.Preview.IsEmpty&&n.Preview==Control.Preview;
    // The main key ends a held nudge even if modifiers were released first.
    internal bool KeyUp(string main)=>KeyUp(main,0);
    internal bool KeyUp(string main,long token){
        if(!held.TryGetValue(main,out var owner)||owner!=token)return false;
        held.Remove(main);
        if(repeat is not {} n || n.Owner.Main!=main)return false;
        bool committed=false;
        doc.Exclusive(()=>{
            if(!OwnsPreview(n)){Cancel();return;}
            repeat=null;Control.Commit();committed=true;
        });
        return committed;
    }

    // Keep the original sub-tick pointer location separately from the exact
    // note chosen by hit testing. Stationary and horizontal motions have dt=0.
    internal long BeginPixel(RevisionKey key,Viewport pane,CanvasPixel pixel,bool append=false,double tolerance=7)=>
        BeginPixel(key,pane,pixel,out _,append,tolerance);
    internal long BeginPixel(RevisionKey key,Viewport pane,CanvasPixel pixel,out long? selectedTick,bool append=false,double tolerance=7)=>
        StartPixel(key,pane,pixel,out selectedTick,append,tolerance,false);
    internal long RefinePixel(RevisionKey key,Viewport pane,CanvasPixel pixel,out long? selectedTick)=>
        StartPixel(key,pane,pixel,out selectedTick,false,7,true);
    long StartPixel(RevisionKey key,Viewport pane,CanvasPixel pixel,out long? selectedTick,bool append,double tolerance,bool refine){
        selectedTick=null;
        if(mode!=EditMode.Canvas||Captured)return 0;
        var frame=doc.View;
        if(refine&&Tool is not (EditTool.Select or EditTool.Box))throw new ChartEditException("ACTION","请先使用选择或框选工具");
        if(frame.Key!=key||!pane.Matches(key))throw new ChartEditException("STALE","画布或文档已更换");
        var point=Tool is EditTool.Select or EditTool.Width or EditTool.Erase
            ?pane.GesturePoint(frame,pixel,tolerance):pane.Point(pixel);
        long token=BeginGesture(key,point,append,pane,pane.Tick(pixel.Y),pane.Tick(pixel.Y,divisions),pixel.Y,tolerance,refine,pixel.X);
        if(Tool==EditTool.Select)selectedTick=point.Tick;
        return token;
    }
    internal long BeginEmptyBox(RevisionKey key,Viewport pane,CanvasPixel pixel,bool append,bool refine){
        if(mode!=EditMode.Canvas||Captured||Tool!=EditTool.Select)return 0;
        if(doc.View.Key!=key||!pane.Matches(key)||!pane.Contains(pixel))throw new ChartEditException("STALE","画布已变更");
        var point=pane.Point(pixel);
        var token=Interlocked.Increment(ref sequence);
        active=new(token,key,point,null,EditTool.Box,append,Control.Selection,pane,pane.Tick(pixel.Y),pixel.Y,7,refine,0,pixel.X);
        return token;
    }
    internal bool UpdatePixel(long token,Viewport pane,CanvasPixel pixel)=>Pixel(token,pane,pixel,false);
    internal bool EndPixel(long token,Viewport pane,CanvasPixel pixel)=>Pixel(token,pane,pixel,true);
    bool Pixel(long token,Viewport pane,CanvasPixel pixel,bool release){
        if(active is not {} g||token!=g.Token||g.Pane==null)return false;
        if(g.Pane!=pane){Cancel();return false;}
        try{
            var point=pane.Point(pixel);
            bool blankClick=false;
            double? tick=null;
            if(g.Tool==EditTool.Box){
                bool small=Math.Max(Math.Abs(pixel.X-g.PressX),Math.Abs(pixel.Y-g.PointerY))<3*pane.DpiScale;
                blankClick=small&&Tool==EditTool.Select;
                if(!small)tick=pane.Tick(pixel.Y);
            }
            if(g.Edge!=0)point=EdgePoint(g,pane,pixel);
            else if(g.Tool==EditTool.Erase){
                // Keep the original identity through zoom and tiny pointer motion.
                // Empty space, an equal-distance tie or a different row cancels.
                try{
                    var frame=doc.View;
                    point=pane.GesturePoint(frame,pixel,g.Tolerance);
                    if(frame.Key!=g.Key||GestureTarget(frame,point,pane).Index!=g.Hit!.Index){
                        Cancel();return false;
                    }
                }
                catch(ChartEditException ex)when(ex.Code is "MISS" or "AMBIGUOUS"){Cancel();return false;}
            }else if(g.Hit!=null){
                double delta=pane.Tick(pixel.Y)-g.PointerTick;
                if(g.Tool==EditTool.Select&&Math.Abs(pixel.Y-g.PointerY)<2*pane.DpiScale)delta=0;
                long offset=(long)Math.Round(delta,MidpointRounding.AwayFromZero);
                point=point with{Tick=g.Origin.Tick+offset};
                // A nonzero raw movement may cross a subdivision while its
                // rounded tick is unchanged. Never snap a pure horizontal drag.
                if(g.Tool==EditTool.Select&&delta!=0)
                    tick=pane.Tick(pixel.Y,divisions,g.Origin.Tick-g.PointerTick);
            }else if(g.Tool==EditTool.Place)tick=pane.Tick(pixel.Y,divisions);
            return release?EndGesture(token,point,tick,blankClick):UpdateGesture(token,point,tick,inTransit:true);
        }catch{Cancel();throw;}
    }

    // The two painted half-rows of an authored stack share one tick.
    // Keep physical source ties and ties across distinct ticks ambiguous.
    internal static Item? HalfLayer(Item a,Item b,double y,double center){
        if(a.Reference is not {} first||b.Reference is not {} second||y==center||
           (first.Short.Kind==Variant.AirUC)==(second.Short.Kind==Variant.AirUC))return null;
        return (y<center)==(first.Short.Kind==Variant.AirUC)?a:b;
    }
    Item GestureTarget(Frame f,ChartPoint p,Viewport? pane,double? y=null){
        ReadOnlySpan<Item> rows=pane==null?f.Items.AsSpan():pane.RecordsAt(f,p.Tick);
        Item? hit=null;
        bool pair=false;
        foreach(var row in rows){
            if(row.Tick!=p.Tick||p.Lane<row.X||p.Lane>=row.X+row.Width)continue;
            if(hit==null){hit=row;continue;}
            if(pair||!f.NativeLayers||hit.Reference is not {} first||row.Reference is not {} second||
               (first.Short.Kind==Variant.AirUC)==(second.Short.Kind==Variant.AirUC))
                throw new ChartEditException("AMBIGUOUS","多个对象重叠，请先按物理编号选择");
            if(Control.Selection is [var index]&&(index==hit.Index||index==row.Index)){
                if(index==row.Index)hit=row;
            }else if(Tool!=EditTool.Erase&&pane!=null&&y is double pixelY&&
                     HalfLayer(hit,row,pixelY,pane.Y(p.Tick)) is {} picked){
                hit=picked;
            }else
                throw new ChartEditException("AMBIGUOUS","这里有两层音符。请用 Ctrl + 右键打开参数卡，切换并单选要操作的音符。");
            pair=true;
        }
        return hit??throw new ChartEditException("MISS","未命中物理记录");
    }
    internal long Begin(RevisionKey key,ChartPoint p,bool append=false)=>BeginGesture(key,p,append,null,0,p.Tick);
    long BeginGesture(RevisionKey key,ChartPoint p,bool append,Viewport? pane,double pointerTick,double cursorTick,double pointerY=0,double tolerance=7,bool refine=false,double? pressX=null){
        if(mode!=EditMode.Canvas||Captured)return 0;
        Valid(p);
        var f=doc.View;
        if(f.Key!=key)throw new ChartEditException("STALE","指针按下时文档已变化");
        Item? hit=null;int edge=0;
        if(Tool is EditTool.Select or EditTool.Width or EditTool.Erase){
            hit=GestureTarget(f,p,pane,pointerY);
            if(refine&&Tool==EditTool.Select){Control.ToggleAt(key,hit.Index);return 0;}
            if(append && Tool==EditTool.Select){Control.SelectAt(key,true,hit.Index);return 0;}
            if(!refine&&!append&&pane!=null&&pressX is double x&&Tool is EditTool.Select or EditTool.Width)
                edge=Side(pane,hit,x);
            if(!Control.Selection.Contains(hit.Index)||edge!=0&&Control.Selection.Length>1)
                Control.SelectAt(key,false,hit.Index);
            if(Tool is EditTool.Width or EditTool.Erase && Control.Selection.Length!=1)
                throw new ChartEditException("GROUP","改宽或擦除工具只接受单个目标");
        }
        // A hit identifies an integer note. A later paste should use the actual
        // cursor position even when the placement preview was cancelled.
        cursor=(cursorTick,p.Lane);
        var token=Interlocked.Increment(ref sequence);
        active=new(token,key,p,hit,Tool,append,Control.Selection,pane,pointerTick,pointerY,tolerance,refine,edge,pressX??0);
        if(Tool is EditTool.Erase or EditTool.Place)UpdateGesture(token,p,cursorTick);
        return token;
    }

    // Mixing a chart-space release into a pixel capture would bypass the
    // viewport identity check and drop the original grab offset.
    internal bool Update(long token,ChartPoint p)=>active?.Pane==null&&UpdateGesture(token,p,inTransit:true);
    internal bool End(long token,ChartPoint p)=>active?.Pane==null&&EndGesture(token,p);

    // Vertical snapping is skipped for pure horizontal drags, including existing N.
    // Preserve fractional ticks up to the actual grid snap. For a 480/7
    // subdivision 34.4 ticks is above the midpoint, 34 integer ticks below it.
    bool UpdateGesture(long token,ChartPoint p,double? rawTick=null,bool inTransit=false){
        if(active is not {} g||token!=g.Token)return false;
        if(mode!=EditMode.Canvas||g.Key!=doc.View.Key||!g.Selected.SequenceEqual(Control.Selection)){
            Cancel();return false;
        }
        DragBlockReason=null;
        try{
            Valid(p);
            if(g.Tool==EditTool.Box)return true;
            if(g.Edge!=0){
                var key=g.Hit!;
                int newWidth=g.Edge<0?key.X+key.Width-p.Lane:p.Lane-key.X+1;
                if(newWidth==key.Width){Control.Cancel();return true;}
                Control.PreviewAt(g.Key,new Request(EditKind.Width,Width:newWidth){FixedRight=g.Edge<0});
                return true;
            }
            long VisibleAnchor(){
                long at=doc.Snap(rawTick??p.Tick,divisions);
                return g.Pane is {} pane?VisibleTick(at,pane.Origin,pane.Far):at;
            }
            if(g.Tool==EditTool.Place){
                Control.PreviewAt(g.Key,new(EditKind.Add,VisibleAnchor(),p.Lane,width,brush));
            }else if(g.Tool==EditTool.Erase){
                var hit=g.Hit!;
                if(hit.Tick!=p.Tick||p.Lane<hit.X||p.Lane>=hit.X+hit.Width){Cancel();return false;}
                Control.PreviewAt(g.Key,new(EditKind.Delete));
            }else{
                var hit=g.Hit!;
                int dx=p.Lane-g.Origin.Lane;
                bool stationary=rawTick==null&&p.Tick==g.Origin.Tick;
                long dt=g.Tool==EditTool.Width||stationary?0:VisibleAnchor()-hit.Tick;
                if(dx==0&&dt==0){Control.Cancel();return true;}
                Control.PreviewAt(g.Key,g.Tool==EditTool.Width?
                    new(EditKind.Width,Width:hit.Width+dx):new(EditKind.Move,dt,dx));
            }
            return true;
        }catch(ChartEditException e)when(inTransit && e.Code is ("LANE_OVERLAP" or "OFFSCREEN") &&
                g.Tool is EditTool.Select or EditTool.Width or EditTool.Place){
            // Reserve lane collisions only for motion events. Invalid initial
            // placements, invalid releases, N policy and stale targets stay strict.
            Control.Cancel();
            DragBlockReason=e.Message;
            return true;
        }catch{Cancel();throw;}
    }
    bool EndGesture(long token,ChartPoint p,double? rawTick=null,bool blankClick=false){
        if(active is not {} g||token!=g.Token)return false;
        bool finished=false;
        doc.Exclusive(()=>{
            // Always evaluate the exact release point, even when the last
            // delivered motion had a valid preview or an occupied destination.
            if(!UpdateGesture(token,p,rawTick))return;
            active=null;
            if(g.Tool==EditTool.Box){
                if(blankClick){
                    if(!g.Refine&&!g.Append)Control.SelectAt(g.Key,false);
                    finished=true;return;
                }
                long lo=Math.Min(g.Origin.Tick,p.Tick),hi=Math.Max(g.Origin.Tick,p.Tick);
                if(rawTick is double stop){
                    lo=(long)Math.Ceiling(Math.Min(g.PointerTick,stop));
                    hi=(long)Math.Floor(Math.Max(g.PointerTick,stop));
                }
                if(g.Pane is {} view){
                    lo=Math.Max(lo,(long)Math.Ceiling(view.Origin));
                    hi=Math.Min(hi,(long)Math.Floor(view.Far));
                }
                int left=Math.Min(g.Origin.Lane,p.Lane),right=Math.Max(g.Origin.Lane,p.Lane)+1;
                if(g.Refine){
                    if(lo<=hi)Control.SubtractBox(g.Key,lo,hi+1,left,right);
                }else if(lo>hi)Control.SelectAt(g.Key,g.Append);
                else Control.Box(lo,hi+1,left,right,g.Append);
            }
            else if(!Control.Preview.IsEmpty){
                Control.Commit();
                if(g.Edge!=0)Control.SelectAt(doc.View.Key,false,g.Hit!.Index);
            }
            finished=true;
        });
        return finished;
    }
}
