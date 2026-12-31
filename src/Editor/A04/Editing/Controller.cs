namespace AStudio;

internal enum EditMode { Canvas, Text, Modal, Binding, Unfocused, Perspective, ReadOnly, Playing }
internal enum EditKind { Add, Move, Width, Turn, Mirror, Delete, Copy, Paste, Undo, Redo, SetEx, Fill }
internal sealed record Request(EditKind Action, long Ticks=0, int Lanes=0, int Width=0, Variant? Kind=null){ internal bool AlignOrigin{get;init;} internal bool FixedRight{get;init;} internal bool ExactSite110{get;init;} internal Shape[]? FillNotes{get;init;} }
internal sealed record Availability(bool Enabled,string Code,string Reason);

// One controller per viewport. A second viewport may change the same document.
// Bind physical indices only to the revision that was actually displayed.
internal sealed partial class Controller
{
    readonly Document doc;
    RevisionKey seen;
    ImmutableArray<int> selection=[];
    ImmutableArray<Shape> clipboard=[], physicalOrder=[];
    // The legacy cursor uses selection order. Typed pins use the bounding corner
    // and physical row order, independent of how the selection was assembled.
    ImmutableArray<Change> preview=[];
    EditMode mode=EditMode.Canvas;

    internal Controller(Document document){doc=document;seen=document.View.Key;}
    static ChartEditException Fail(string code,string reason)=>new(code,reason);
    static ChartEditException Stale()=>Fail("STALE","谱面修订已变化，请重新选取");
    // A retained T/G label does not prove that the current rows can be appended to.
    // The engine checks the original column tokens and terminator on each revision.
    internal static string? AppendError(Frame f)=>f.Layout switch{
        "B"=>null,
        "T" or "G"=>f.AppendBlock,
        _=>"TAIL"
    };
    internal static bool HasTemplate(Frame f)=>AppendError(f)==null;
    void Sync(Frame f){
        if(seen==f.Key)return;
        if(seen.Document!=f.Key.Document){clipboard=[];physicalOrder=[];}
        seen=f.Key;selection=[];preview=[];draft=null;placed=null;
    }
    T Read<T>(Func<T> get){
        T result=default!;
        doc.Exclusive(()=>{Sync(doc.View);result=get();});
        return result;
    }
    internal ImmutableArray<int> Selection=>Read(()=>selection);
    internal ImmutableArray<Change> Preview=>Read(()=>preview);
    internal ImmutableArray<Item> Blocked=>Read(()=>selection.Select(i=>doc.View.Items[i]).Where(a=>a.Reference==null).ToImmutableArray());
    internal void Context(EditMode next)=>doc.Exclusive(()=>{Sync(doc.View);mode=next;preview=[];draft=null;});
    internal void Cancel()=>doc.Exclusive(()=>{Sync(doc.View);preview=[];draft=null;});
    internal void Clear()=>doc.Exclusive(()=>{Sync(doc.View);selection=[];preview=[];draft=null;});

    void CheckContext(bool write){
        if(mode==EditMode.Canvas || (!write && mode==EditMode.ReadOnly))return;
        throw mode switch {
            EditMode.ReadOnly=>Fail("READ_ONLY","只读上下文禁止修改与历史操作"),
            EditMode.Perspective=>Fail("PERSPECTIVE","对照视角不接受编辑输入"),
            EditMode.Playing=>Fail("PLAYING","等待试听停止并冻结逻辑位置"),
            _=>Fail("FOCUS","焦点由输入框、设置、弹窗或其他窗口持有")
        };
    }

    internal void Select(params int[] indices)=>SelectAt(doc.View.Key,false,indices);
    internal void Append(params int[] indices)=>SelectAt(doc.View.Key,true,indices);
    internal void SelectAt(RevisionKey key,bool append,params int[] indices){
        doc.Exclusive(()=>{
            var f=doc.View;Sync(f);
            if(key!=f.Key)throw Stale();
            CheckContext(false);
            List<int> chosen=append?[..selection]:[];
            var unique=chosen.ToHashSet();
            foreach(int i in indices){
                if((uint)i>=(uint)f.Items.Length || f.Items[i].Index!=i)
                    throw Fail("TARGET",$"位置 #{i} 没有可定位的物理记录");
                if(unique.Add(i))chosen.Add(i);
            }
            selection=[..chosen];preview=[];draft=null;
        });
    }
    internal void Box(long from,long to,int left,int right,bool append=false){
        if(from<0||from>=to||to>1_000_000_001||left<0||left>=right||right>16)
            throw Fail("BOUNDS","选框必须为有效的半开区间");
        var f=doc.View;
        var hit=f.Items.Where(n=>n.Tick>=from && n.Tick<to && n.X<right && n.X+n.Width>left);
        SelectAt(f.Key,append,hit.OrderBy(n=>n.Tick).ThenBy(n=>n.X).ThenBy(n=>n.Index).Select(n=>n.Index).ToArray());
    }
    internal void Hit(long tick,int lane,bool append=false){
        var f=doc.View;
        if(tick<0||tick>1_000_000_000||lane<0||lane>=16)throw Fail("BOUNDS","点击位置越界");
        var targets=f.Items.Where(n=>n.Tick==tick && n.X<=lane && lane<n.X+n.Width).Select(n=>n.Index).ToArray();
        if(targets.Length==0)throw Fail("MISS","该位置没有物理记录");
        if(targets.Length>1)throw Fail("AMBIGUOUS","该位置有多个对象，请按物理序号选择");
        SelectAt(f.Key,append,targets);
    }
    static Variant Flip(Variant kind)=>kind switch {
        Variant.ExLeft=>Variant.ExRight,Variant.ExRight=>Variant.ExLeft,
        Variant.ExRotateLeft=>Variant.ExRotateRight,Variant.ExRotateRight=>Variant.ExRotateLeft,
        Variant.FlickLeft=>Variant.FlickRight,Variant.FlickRight=>Variant.FlickLeft,
        _=>kind
    };
    static Shape Shift(Shape n,long dt,int dx){
        try{return n with{Tick=checked(n.Tick+dt),X=checked(n.X+dx)};}
        catch(OverflowException){throw Fail("BOUNDS","时间或轨道偏移溢出");}
    }
    static void Validate(Frame f,ImmutableArray<Change> changes){
        if(changes.IsEmpty)throw Fail("NO_CHANGE","本次操作没有改变任何对象");
        if(f.Layout!="B"&&changes.Length==f.Items.Length && changes.All(c=>c.After==null))
            throw Fail("NO_TEMPLATE","不能直接擦除全部物件。空白起稿可逐步撤销至初始状态。");
        var destinations=new LaneClaims(f.WorkingCopy);
        var replaced=new HashSet<int>();
        foreach(var ch in changes){
            if(ch.Index>=0)replaced.Add(ch.Index);
            if(ch.After is not {} n)continue;
            var old=ch.Before;
            if(old?.Kind==Variant.Flick){
                if(n.Kind!=Variant.Flick||!f.WorkingCopy&&(n.Width!=old.Width||n.Tick!=old.Tick)||n==old)
                    throw Fail("N_EXISTING",$"#{ch.Index} FLICK N 不能改向");
            }else if(n.Kind==Variant.Flick)throw Fail("N_CREATE","禁止新增或改成 FLICK N");
            if(n.IsNative&&!f.NativeLayers)throw LaneClaims.LayerDenied();
            destinations.Reserve(n);
            if(old!=null && n.Type!=old.Type)throw Fail("KIND",$"#{ch.Index} 不能跨类型改向");
        }
        // Check only the final geometry. Unchanged selected members are stationary too.
        foreach(var item in f.Items){
            if(!replaced.Contains(item.Index))
                destinations.Check(item.Tick,item.X,item.Width,item.Location,item.ClaimKind);
        }
    }
    ImmutableArray<Change> Plan(Frame f,Request r){
        CheckContext(r.Action!=EditKind.Copy);
        if(preview.Length!=0)throw Fail("PREVIEW","请先提交或取消当前预览");
        Variant kind()=>r.Kind??throw Fail("TYPE","缺少短键方向");
        switch(r.Action){
            case EditKind.Undo:
            case EditKind.Redo:
                if((r.Action==EditKind.Undo?f.UndoCount:f.RedoCount)==0)throw Fail("HISTORY","当前没有可用的历史操作");
                if(!f.Ledger.CanWalk(f,r.Action==EditKind.Undo))throw Fail("HISTORY_FULL",LedgerSize.Exhausted);
                return [];
            case EditKind.Fill:{
                if(!f.WorkingCopy)throw Fail("READ_ONLY","仅可在工作副本中批量填充音符。");
                if(r.FillNotes is not {Length:>=2 and <=1024} points)
                    throw Fail("GROUP_SIZE","一次填充需要 2 至 1024 枚音符。");
                // Freeze the proposed rows now. Prepare validates this exact
                // group against the same frame as ordinary Add and Paste.
                var fill=ImmutableArray.CreateBuilder<Change>(points.Length);
                long previous=0;
                foreach(var point in points){
                    if(point is not {Kind:Variant.Tap or Variant.ExUp or Variant.FlickAuto})
                        throw Fail("KIND","填充仅支持 Tap、ExTap 或 Flick。");
                    if(fill.Count!=0&&point.Tick<=previous)
                        throw Fail("ORDER","填充音符的时刻必须严格递增。");
                    fill.Add(new(-1,null,point));
                    previous=point.Tick;
                }
                return fill.MoveToImmutable();
            }
            case EditKind.Add:
                if(kind() is Variant.FlickLeft or Variant.FlickRight)
                    throw Fail("FLICK_STEPS","请先放置 FlickAuto，再选中该键通过 Turn 改向 FlickLeft 或 FlickRight");
                return [new(-1,null,new Shape(kind(),r.Ticks,r.Lanes,r.Width))];
            case EditKind.Paste:
                if(clipboard.IsEmpty)throw Fail("CLIPBOARD","当前文档没有可用的剪贴内容");
                if(r.Ticks is <0 or >1_000_000_000 || r.Lanes is <0 or >15)throw Fail("BOUNDS","粘贴锚点越界");
                var notes=r.AlignOrigin?physicalOrder:clipboard;
                long dt=r.Ticks-(r.AlignOrigin?notes.Min(n=>n.Tick):notes[0].Tick);
                int dx=r.Lanes-(r.AlignOrigin?notes.Min(n=>n.X):notes[0].X);
                return notes.Select(n=>new Change(-1,null,Shift(n,dt,dx))).ToImmutableArray();
        }
        if(selection.IsEmpty)throw Fail("EMPTY","请先选中完整的独立短键");
        var edits=ImmutableArray.CreateBuilder<Change>();
        foreach(int i in selection){
            var item=f.Items[i];
            if(item.Reference is not {} target)throw Fail("PROTECTED",$"{item.Location} · {item.Block??"只读对象"}");
            var n=target.Short;
            if(r.Action==EditKind.SetEx){
                if(!f.WorkingCopy||!f.NativeLayers||selection.Length!=1||
                   !(n.Type==1&&kind()==Variant.ExUp||n.Type==2&&kind()==Variant.Tap))
                    throw Fail("KIND","仅可切换单个可编辑 Tap 的 EX 属性");
                // One atomic exchange. Never let the generic Move / Turn path
                // change the format of an existing physical row in place.
                return [new(i,n,null),new(-1,null,n with{Kind=kind()})];
            }
            if(r.Action==EditKind.Copy){
                if(n.Kind==Variant.Flick)throw Fail("N_CREATE","复制存量 FLICK N 会形成未授权新增");
                continue;
            }
            if(n.Kind==Variant.Flick && (r.Action==EditKind.Turn || !f.WorkingCopy&&(r.Action==EditKind.Width || r.Action==EditKind.Move && r.Ticks!=0)))
                throw Fail("N_EXISTING",$"{item.Location} FLICK N 不能改向");
            Shape? next=r.Action switch {
                EditKind.Delete=>null,
                EditKind.Move=>Shift(n,r.Ticks,r.Lanes),
                EditKind.Turn=>n with{Kind=kind()},
                EditKind.Width when f.WorkingCopy&&r.Width is >=1 and <=16=>
                    Shift(n,r.Ticks,r.ExactSite110?r.Lanes:r.FixedRight?n.Width-r.Width:0) with{Width=r.Width},
                EditKind.Width when r.FixedRight&&r.Width is >=1 and <=16=>n with{X=n.X+n.Width-r.Width,Width=r.Width},
                EditKind.Width=>n with{Width=r.Width},
                EditKind.Mirror=>n with{X=16-n.X-n.Width,Kind=Flip(n.Kind)},
                _=>throw Fail("ACTION","无法识别的编辑动作")
            };
            // A centred mirror or a width already equal to the requested value needs no write.
            if(next!=n)edits.Add(new(i,n,next));
        }
        return edits.ToImmutable();
    }

    ImmutableArray<Change> Prepare(Frame f,RevisionKey key,Request r){
        Sync(f);
        if(key!=f.Key)throw Stale();
        var group=Plan(f,r);
        if(r.Action is not (EditKind.Undo or EditKind.Redo or EditKind.Copy))Validate(f,group);
        if(r.Action is EditKind.Add or EditKind.Paste or EditKind.Fill && AppendError(f) is {} code)
            throw Fail(code,code=="NO_EOL"?"文本末条记录没有可沿用的换行":"文本无有效独立短键模板或尾列不一致");
        return group;
    }
    internal Availability Can(RevisionKey key,Request r){
        try{doc.Exclusive(()=>Prepare(doc.View,key,r));return new(true,"OK","");}
        catch(ChartEditException e){return new(false,e.Code,e.Message);}
    }
    void Publish(Frame f,ImmutableArray<Change> changes){
        Op Bind(Change c){
            if(c.Index==-1)return Op.Add(c.After!);
            var t=f.Items[c.Index].Reference;
            if(t==null||t.Short!=c.Before)throw Stale();
            return c.After is {} n?Op.Edit(t,n):Op.Drop(t);
        }
        doc.Apply(f.Key,changes.Select(Bind).ToArray());
        Sync(doc.View);
    }
    internal void Execute(RevisionKey key,Request r)=>doc.Exclusive(()=>{
        var f=doc.View;
        draft=null;
        var group=Prepare(f,key,r);
        switch(r.Action){
            case EditKind.Copy:
                Shape ItemAt(int index)=>f.Items[index].Reference!.Short;
                var copied=selection.Select(ItemAt).ToImmutableArray();
                var ordered=selection.Order().Select(ItemAt).ToImmutableArray();
                clipboard=copied;physicalOrder=ordered;
                return;
            case EditKind.Undo: doc.Undo(f.Key);break;
            case EditKind.Redo: doc.Redo(f.Key);break;
            default: Publish(f,group);return;
        }
        Sync(doc.View);
    });
    // Short forms for synchronous callers. Asynchronous input carries the displayed Key.
    void Submit(Request request)=>Execute(doc.View.Key,request);
    internal void Copy()=>Submit(new(EditKind.Copy));
    internal void Paste(long tick,int x)=>Submit(new(EditKind.Paste,tick,x));
    internal void Add(Shape n)=>Submit(new(EditKind.Add,n.Tick,n.X,n.Width,n.Kind));
    internal void Move(long dt,int dx)=>Submit(new(EditKind.Move,dt,dx));
    // Snap only the anchor. Rounding every member would alter unquantised intervals.
    internal void MoveAnchor(double rawTick,int divisions,int x,bool previewOnly=false)=>doc.Exclusive(()=>{
        var f=doc.View;Sync(f);CheckContext(true);
        draft=null;
        if(previewOnly)preview=[];
        if(selection.IsEmpty)throw Fail("EMPTY","请先选择一个锚点");
        if(x is <0 or >15)throw Fail("BOUNDS","锚点轨道越界");
        var anchor=f.Items[selection[0]];
        Request r=new(EditKind.Move,doc.Snap(rawTick,divisions)-anchor.Tick,x-anchor.X);
        if(previewOnly)PreviewAt(f.Key,r);else Execute(f.Key,r);
    });
    internal void Width(int width)=>Submit(new(EditKind.Width,Width:width));
    internal void Turn(Variant kind)=>Submit(new(EditKind.Turn,Kind:kind));
    internal void Mirror()=>Submit(new(EditKind.Mirror));
    internal void Delete()=>Submit(new(EditKind.Delete));
    internal void Undo()=>Submit(new(EditKind.Undo));
    internal void Redo()=>Submit(new(EditKind.Redo));
    internal void PreviewMove(long dt,int dx)=>PreviewAt(doc.View.Key,new(EditKind.Move,dt,dx));
    internal void PreviewAt(RevisionKey key,Request r)=>doc.Exclusive(()=>{
        var f=doc.View;Sync(f);
        if(f.Key!=key)throw Stale();
        draft=null;
        // A failed pointer update must not leave a previously valid target armed.
        preview=[];
        if(r.Action is EditKind.Copy or EditKind.Undo or EditKind.Redo)throw Fail("ACTION","历史与复制不能作为预览");
        preview=Prepare(f,key,r);
    });
    internal void Commit()=>doc.Exclusive(()=>{
        var f=doc.View;
        if(f.Key!=seen){Sync(f);throw Stale();}
        CheckContext(true);
        if(preview.IsEmpty)throw Fail("PREVIEW","没有可提交的预览");
        var batch=preview;preview=[];
        Publish(f,batch);
    });
}
