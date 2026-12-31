using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
namespace AStudio;

// A segment uses one coordinate model throughout: absolute chart ticks,
// the left edge in lanes, width, and the air height in Margrete units.
// Physical grid coordinates always refer to centres. Never substitute its integer
// fallback for a fractional or out-of-bounds left edge.
internal static class AirUnits110 {
    internal static string Number(double v)=>v.ToString("0.######",CultureInfo.InvariantCulture);
    internal static string Clock(long tick)=>tick.ToString(CultureInfo.InvariantCulture);
    internal static double ToChuni(double z)=>1+z*.5;
    internal static long Tick(string? raw){
        if(!long.TryParse(raw?.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out long tick)||tick>DeskMotion.Limit)
            throw new InvalidDataException("时间须为 0 到 "+DeskMotion.Limit+" 的整数 tick。");
        return tick;
    }
    static double Real(string? raw,string title){
        var input=raw?.Trim()??"";
        var dot=input.IndexOf('.');
        if(dot>=0&&input.Length-dot-1>6||!double.TryParse(input,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,out var result)||!double.IsFinite(result))
            throw new Center813.Invalid(title=="Z"?3:1,$"不支持{title}「{raw}」，请填写数字。");
        return result;
    }
    internal static PenNode Read(PenNode original,string? time,string? x,string? width,string? z,bool sky,bool custom,bool line,bool placing,GridBounds91 grid){
        long tick=Tick(time);
        double axis=Real(x,"中心 X");
        int w=line?0:Center813.Width(width);
        double height=custom?Real(z,"Z"):sky?8:0;
        Center813.Check(original,axis,w,height,custom,placing,grid);
        if(line){
            if(Math.Abs(original.AxisX-axis)<1e-8&&Math.Abs(original.HeightZ-height)<1e-8)
                return original with{Tick=tick};
            return PenNode.Line(tick,axis,height,PenCurve.AirKind(original));
        }
        var next=original with{Tick=tick};
        if(custom&&Math.Abs(height-original.HeightZ)>1e-8)next=next with{Z=height==8?null:height};
        if(w==original.Width&&Math.Abs(original.AxisX-axis)<1e-8)return next;
        return next.WithLaneR6(axis-w*.5,w);
    }
    internal static InkPath Edit(InkPath path,int first,PenNode a,PenNode? end,int curve,int last=-1){
        var nodes=path.Nodes.ToArray();
        var oldA=nodes[first];nodes[first]=a;
        long? oldSecond=null;
        if(end is {} b){
            if(last<0)last=first+1;
            oldSecond=nodes[last].Tick;
            if(path.Pen is "hold" or "airhold")b=b with{X=a.X,Width=a.Width,CenterX=a.CenterX};
            nodes[last]=PenCurve.Bend(path.Pen,b,curve);
        }
        long[]? hits=path.Actions;
        if(hits!=null){
            // Apply both endpoint changes at once. An event on the old
            // second point must not be mistaken for one on the new first.
            bool followFirst=CornerR5.LastAt(path.Nodes,first);
            bool followLast=end!=null&&CornerR5.LastAt(path.Nodes,last);
            hits=hits.Select(t=>followFirst&&t==oldA.Tick?a.Tick:
                followLast&&t==oldSecond?end!.Value.Tick:t).ToArray();
            if(!hits.SequenceEqual(hits.OrderBy(t=>t)))
                throw new InvalidDataException("改动会越过另一个 Action。");
        }
        var next=path with{Nodes=nodes,Actions=hits};
        next.Validate();
        if(Center813.PathChange(path,next) is {} issue){
            int field=a.Tick!=oldA.Tick?0:a.AxisX!=oldA.AxisX?1:a.Width!=oldA.Width?2:a.HeightZ!=oldA.HeightZ?3:
                last<0?-1:nodes[last].Tick!=oldSecond?4:nodes[last].AxisX!=path.Nodes[last].AxisX?5:
                nodes[last].Width!=path.Nodes[last].Width?6:nodes[last].HeightZ!=path.Nodes[last].HeightZ?7:-1;
            if(field>=0)throw new Center813.Invalid(field,issue);
            throw new InvalidDataException(issue);
        }
        return next;
    }
}

internal sealed partial class DesktopWindow {
    sealed record CoordEdit110(RevisionKey Key,int Serial,InkPath? Path,int Row,int Start,long? Action,
        PenNode A,PenNode? B,string Name,bool Sky,bool Locked,PendingInput110? Input=null,int Last=-1,int Pin=-1,long? Beat=null);
    CoordEdit110? coords110;
    readonly Border coordCard110=new(){
        IsVisible=false,Width=328,Background=Brush("#101F2E"),BorderBrush=Brush("#4B6983"),
        VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Left,
        BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(15,12),
        Margin=new Thickness(16,62,16,8),ZIndex=12
    };
    readonly TextBox[] values110=new TextBox[8];
    readonly string[] fieldNames110=["时间 tick","中心 X","键宽","高度 Z"];
    ComboBox? bendPicker110;
    TextBlock coordStatus110=null!;
    readonly Avalonia.Threading.DispatcherTimer coordTimer110=new(){Interval=TimeSpan.FromMilliseconds(230)};
    bool writingCoord110,queuedCoord110,invalidCoord110,finishingCoord110;
    // Deactivation can clear IsActive before the pending edit timer fires.
    // Finish just this validated edit before the input context is detached.
    void FinishCoordSave110(){
        if(!queuedCoord110||closed||modal)return;
        finishingCoord110=true;
        try{FlushCoord110();}finally{finishingCoord110=false;}
    }
    int coordGeneration110;
    Action? refreshToolsR5,syncExR5;
    CheckBox? inspectorEx;
    void ResetCoordSave110(){
        coordTimer110.Stop();
        if(!queuedCoord110)return;
        queuedCoord110=false;
        fieldGhostR5=null;road.WidthPath110=null;road.WidthNote110=null;road.WidthLeftR6=null;
        road.InvalidateVisual();
    }
    void QueueCoord110(InkPath? path=null){
        queuedCoord110=true;
        coordStatus110.Text="输入中";
        coordStatus110.Foreground=Soft;
        if(path!=null)road.WidthPath110=path;
        road.InvalidateVisual();
        coordTimer110.Start();
    }
    void FlushCoord110(){
        if(queuedCoord110&&!writingCoord110)UpdateCoord110(true,true);
    }
    TextBlock coordInfo110=null!;
    TextBox? coordInput110;
    bool setting110;
    int bend110;
    bool moved110;
    void AddCoordinates110(Grid view){
        coordTimer110.Tick+=(_,_)=>FlushCoord110();
        AddHandler(InputElement.PointerPressedEvent,CloseDirectionOutsideR7,Avalonia.Interactivity.RoutingStrategies.Tunnel,true);
        Deactivated+=(_,_)=>{if(directionPickerR7!=null)directionPickerR7.IsDropDownOpen=false;};
        // Commit before another control can change the selection, tool or
        // transport. Moving between fields keeps a single undo step.
        AddHandler(InputElement.PointerPressedEvent,(_,e)=>{
            if(queuedCoord110&&!new Rect(coordCard110.Bounds.Size).Contains(e.GetPosition(coordCard110)))FlushCoord110();
        },Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Grid.SetRow(coordCard110,3);view.Children.Add(coordCard110);
        KeyboardNavigation.SetTabNavigation(coordCard110,KeyboardNavigationMode.Cycle);
    }
    // Drafts belong to the active brush. A saved note's card belongs to
    // the selection and survives changes of tool, focus and playback time.
    bool InspectingR5=>coords110 is {Input:null};
    StackPanel? coordFormR5;
    void LeaveFieldR5(){
        if(InspectingR5)FlushCoord110();
        else if(coords110!=null)CloseCoord110();
    }
    bool HiddenNoteR5=>coords110 is {Sky:true,Input:null}&&!road.Air;
    void SyncCardR5(){
        if(writingCoord110||setting110||coords110 is not {} e)return;
        if(!CoordBoundR5(e)||e.Input!=null&&!CoordLive110(e)){CloseCoord110();return;}
        // The title and explicit close button stay available. Do not replace
        // the editor or its caret as transport frames and tool buttons update.
        if(coordFormR5!=null){
            bool enabled=!Rolling&&CanEditRoad&&!HiddenNoteR5;
            if(coordFormR5.IsEnabled!=enabled){
                if(!enabled&&bendPicker110!=null)bendPicker110.IsDropDownOpen=false;
                if(!enabled&&directionPickerR7!=null)directionPickerR7.IsDropDownOpen=false;
                coordFormR5.IsEnabled=enabled;
            }
        }
    }
    void CloseCoord110(bool focus=false){
        if(writingCoord110)return;
        FlushCoord110();ResetCoordSave110();
        cachedBar110=null;
        // RebuildRoad and StagedSelection can tear down the card inside
        // a commit. The caller still owns the final focus transfer.
        if(coords110!=null){
            if(HiddenNoteR5&&coords110.Path is {} hidden){
                road.UnmarkR5(hidden.Id);
            }
            coordGeneration110++;
            if(directionPickerR7!=null)directionPickerR7.IsDropDownOpen=false;
            directionPickerR7=null;
            coords110=null;coordInput110=null;bendPicker110=null;refreshToolsR5=syncExR5=syncPointsR5=null;
            coordCard110.IsVisible=false;
            coordCard110.Child=null;coordFormR5=null;inspectorEx=null;setting110=false;
            SyncWidth81();SyncToolbarEx();
        }
        if(focus&&road.IsVisible&&IsActive&&!closed&&!modal)road.Focus();
    }
    bool CoordLive110(CoordEdit110 e)=>CanEditRoad&&(!e.Sky||road.Air)&&CoordBoundR5(e);
    bool CoordBoundR5(CoordEdit110 e){
        if(closed||!roadEditing||!ViewingRoad||session.Doc.View.Key!=e.Key||e.Serial!=book.Serial||book.Error!=null)return false;
        if(e.Action!=null&&e.Path is {} owner&&road.Air&&!IsActionOwnerR3(owner))return false;
        if(e.Input is {} input)return InputCurrent110(input);
        if(trail!=null||sliceTick!=null)return false;
        if(e.Path is {} v)return road.Marked.Count==1&&road.Marked.Contains(v.Id)&&
            (e.Action==null||road.MarkedAction==(v.Id,e.Action.Value))&&book.Contains(v.Id);
        return StageRouter.Control.Selection is [var row]&&row==e.Row;
    }
    static int Segment110(InkPath path,int node,Point at,SightPlane p){
        if(path.Nodes.Length<2)return 0;
        if(node>=0)return Math.Max(0,node-1);
        double t=PerspectiveGeometry.AtY(p,at.Y,path.Sky?8:0);
        if(path.Sky&&ContactR5(path,p,at,false,out _,out var segment,out _))return segment-1;
        return Math.Clamp(SkyChange109.LowerBound(path.Nodes,(long)Math.Ceiling(t))-1,0,path.Nodes.Length-2);
    }
    void ShowCoord110(Point at,Grip? pin,RoadHit? hit){
        if(!CanEditRoad||book.Error!=null||sliceTick!=null||trail!=null)return;
        if(pin is {} grip){
            var path=grip.Shape;
            int first=Segment110(path,grip.Node,at,road.Plane);
            if(grip.ActionTick is long act){
                OpenAction110(path,act,Math.Max(0,CornerR5.End(path.Nodes,act)-1),at.X);
            }else{
                long? beat=InspectorBeat110(grip,at);
                // Snapping the Action time must not switch to a neighbouring
                // segment, especially at the approach to a simultaneous corner.
                OpenSegment110(path,first,at.X,grip.Node,beat);
            }
        }else if(hit is {Direct:true} h)OpenNativeCoord110(h.Index,h.Node,at.X);
    }
    void OpenNativeCoord110(int index,M11.Node n,double screenX){
        var row=session.Doc.View.Items[index];
        bool locked=row.Reference?.Short==null;
        bool nativeHold=road.Data?.NativeAirHolds?.Contains(index)==true;
        var a=n.Kind==M11.Kind.AirSlide&&!nativeHold?PenNode.Line((long)n.Tick,n.X+n.Width*.5,n.Height):
            new PenNode((long)n.Tick,(int)n.X,(int)n.Width){Z=n.Elevated?(double)n.Height:null};
        if(!locked||book.LanesR6.ContainsKey(index))a=a.WithLaneR6(road.Data!.LaneXR6(index),a.Width);
        OpenCoord110(new(session.Doc.View.Key,book.Serial,null,index,0,null,a,null,
            nativeHold?"Air Hold":locked?row.Kind:NoteName110(row.Reference!.Short),n.Elevated,locked),screenX);
    }
    // Only rebind a stored object by its persistent id. A stale field in
    // the old form must never write to another row or a replaced path.
    void RestorePathCardR5(CoordEdit110? prior){
        if(prior is not {Input:null,Path:{} old}||!CanEditRoad||old.Sky&&!road.Air||
            book.Current.FirstOrDefault(x=>x.Id==old.Id) is not {} path)return;
        if(prior.Action is long act&&Array.BinarySearch(SkyChange109.Hits(path),act)>=0){
            SelectAction(path,act);
            OpenAction110(path,act,Math.Max(0,CornerR5.End(path.Nodes,act)-1),0);
        }else{
            int start=ReboundPartR5(old,path,prior.Start);
            SelectPath(path);
            OpenSegment110(path,start,0,prior.Pin<path.Nodes.Length?prior.Pin:-1,prior.Beat??prior.Action);
        }
    }
    void OpenAction110(InkPath path,long act,int first,double screen){
        var n=path.ActionPoint(act);
        OpenCoord110(new(session.Doc.View.Key,book.Serial,path,-1,first,act,n,null,"Air Action",true,false),screen);
    }
    void OpenSegment110(InkPath path,int first,double screen,int pin=-1,long? beat=null){
        road.SelectPartR5(path,first);
        var a=path.Nodes[first];
        PenNode? b=path.Nodes.Length>1?path.Nodes[first+1]:null;
        string name=path.Pen switch{
            "line"=>"Air Slide","crush"=>"Air Crush","airhold"=>"Air Hold",
            "tap"=>path.Ex?"EX Tap":"Tap","hold"=>path.Ex?"EX Hold":"Hold","slide"=>path.Ex?"EX Slide":"Slide",
            _=>PenName(path.Pen)};
        OpenCoord110(new(session.Doc.View.Key,book.Serial,path,-1,first,null,a,b,name,path.Sky,false,Pin:pin,Beat:beat),screen);
    }

    void OpenCoord110(CoordEdit110 item,double screenX){
        CloseCoord110();CloseArrowMenu();
        if(!CoordLive110(item))return;
        int generation=++coordGeneration110;
        bool Current()=>generation==coordGeneration110&&coords110!=null;
        coords110=item;setting110=true;
        var stack=new StackPanel{Spacing=7};
        bool line=item.Path?.Pen=="line"||item.Locked&&item.A.Width==0;
        bool pair=item.B!=null,shape=item.Path?.Pen is "line" or "crush";
        bool action=item.Action!=null,hold=item.Path?.Pen is "hold" or "airhold";
        var facing=FacingR7(item);
        var caption=Label(facing==null?item.Name:ArrowGlyph.Rise(facing)?"Air Up":"Air Down",16);
        caption.FontWeight=FontWeight.SemiBold;caption.Foreground=Text;
        var titleSide=new StackPanel{Orientation=Orientation.Horizontal,Spacing=5};
        Button Small(string name,Action callback,int w){
            var b=PanelKey108(name);
            b.Width=w;b.Height=26;b.Padding=new Thickness(1);b.FontSize=13;
            b.Click+=(_,_)=>callback();titleSide.Children.Add(b);return b;
        }
        coordStatus110=Label("",12);
        coordStatus110.VerticalAlignment=VerticalAlignment.Center;
        if(!item.Locked&&item.Input is not {Place:true})titleSide.Children.Add(coordStatus110);
        Small("×",()=>{if(Current())CloseCoord110(true);},27);
        var title=FillRow108("*,Auto",caption,titleSide);
        TextBlock Sub(string text){
            var mark=Label(text,12);mark.Foreground=SkySoft109;mark.VerticalAlignment=VerticalAlignment.Center;return mark;
        }
        if(pair){
            var ta=Sub("起点");ta.Foreground=Mint;
            var tb=Sub("终点");tb.Foreground=Mint;
            stack.Children.Add(FillRow108("69,*,*",Sub("坐标"),ta,tb));
        }
        TextBox Field(int col,int k,PenNode n){
            var input=AxisEntry108((col==0?"起点":"终点")+fieldNames110[k],"");
            input.FontSize=14;input.Padding=new Thickness(6,2);input.Margin=new Thickness(0,0,5,0);
            input.MinHeight=28;input.Height=30;input.MaxLength=20;
            input.Text=k switch{0=>AirUnits110.Clock(n.Tick),1=>AirUnits110.Number(n.AxisX),
                2=>n.Width.ToString(CultureInfo.InvariantCulture),_=>AirUnits110.Number(n.HeightZ)};
            if(item.Input is {} draft&&(col==1&&draft.BlankTail&&(k==0||!hold&&k!=2)||col==0&&draft.BlankHead&&k is 1 or 3))
                input.Text="";
            input.IsReadOnly=item.Locked;
            if(input.IsReadOnly){input.Foreground=Soft;input.Background=SkyDim109;input.IsTabStop=false;}
            values110[k+col*4]=input;
            if(!input.IsReadOnly)input.GotFocus+=(_,_)=>coordInput110=input;
            input.PropertyChanged+=(_,args)=>{
                if(setting110||args.Property!=TextBox.TextProperty||!Current())return;
                if(hold&&pair&&k is 1 or 2){
                    setting110=true;
                    try{values110[(1-col)*4+k].Text=input.Text;}finally{setting110=false;}
                }
                UpdateCoord110(false);
            };
            return input;
        }
        Array.Clear(values110);
        for(int k=0;k<4;k++){
            if(action&&k is not (0 or 2)||!action&&k==2&&line||k==3&&!shape&&!item.Locked)continue;
            if(k==3&&!item.Sky)continue;
            var name=Sub(fieldNames110[k]);
            var a=Field(0,k,item.A);
            stack.Children.Add(item.B is {} b?FillRow108("66,*,*",name,a,Field(1,k,b)):FillRow108("66,*",name,a));
        }
        if(facing!=null)
            stack.Children.Add(FillRow108("66,*,78",Sub("方向"),CreateDirectionR7(item,facing,Current),CreateInvertR8(item,Current)));
        bend110=item.B is {} target&&item.Path is {} owner?PenCurve.Kind(owner.Pen,target):0;
        if(pair&&(item.Last<0||item.Input is {Place:true,Trail:not null})&&item.Path is {Pen:"line" or "slide" or "crush"} stroke){
            var (order,names)=PenCurve.Menu813(stroke.Pen);
            var picker=bendPicker110=new ComboBox{
                Name="easing110",HorizontalAlignment=HorizontalAlignment.Stretch,
                MinHeight=28,Height=30,FontSize=14,MaxDropDownHeight=168,
                Margin=new Thickness(0,0,5,0),Padding=new Thickness(7,1),
                ItemsSource=names,SelectedIndex=Array.IndexOf(order,bend110)
            };
            Avalonia.Automation.AutomationProperties.SetName(picker,"缓动");
            ToolTip.SetTip(picker,(stroke.Sky?"这里的修改只作用于本段，轮盘保留上次手选的缓动。\n":"")+
                "滚轮切换缓动。R 后的数字是 RPE 缓动编号。\n回弹超出轨道、高度或键宽范围时，停在边界。"+
                (shape?"\nSiSo 等组合的前两位控制 X，后两位控制 Z。":""));
            picker.SelectionChanged+=(_,_)=>{
                int index=picker.SelectedIndex;
                if(setting110||!Current()||(uint)index>=(uint)order.Length)return;
                picker.IsDropDownOpen=false;
                if(order[index]==bend110)return;
                int chosen=order[index];
                bend110=chosen;UpdateCoord110(false);FlushCoord110();
                if(!invalidCoord110&&stroke.Pen=="slide")RememberCurveR7("slide",chosen);
            };
            picker.AddHandler(InputElement.PointerWheelChangedEvent,(_,e)=>{
                if(!Current()||picker.IsDropDownOpen||e.Delta.Y==0)return;
                e.Handled=true;
                picker.SelectedIndex=Math.Clamp(picker.SelectedIndex-Math.Sign(e.Delta.Y),0,order.Length-1);
            },Avalonia.Interactivity.RoutingStrategies.Tunnel);
            stack.Children.Add(FillRow108("66,*",Sub(item.Last<0?"缓动":"末段缓动"),picker));
        }
        coordInfo110=Sub("");
        coordInfo110.TextWrapping=TextWrapping.Wrap;coordInfo110.MinHeight=21;
        stack.Children.Add(coordInfo110);
        InspectorTools110(stack,item,caption,Current);
        // Slide moves this control into a nested row just below.
        inspectorEx=stack.Children.OfType<CheckBox>().FirstOrDefault(c=>c.Name=="noteEx110");
        if(inspectorEx!=null)inspectorEx.IsCheckedChanged+=(_,_)=>{if(Current())SyncToolbarEx();};
        AddSlideLineR8(stack,item,Current);
        AddGroundPropertiesR8(stack,item,Current);
        AddCrushPropertiesR8(stack,item,Current);
        AddSlideSegments81(stack,item,Current);
        if(!item.Locked&&item.Input is {Place:true}){
            var commands=new StackPanel{Spacing=6,Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            var cancel=PanelKey108("取消");cancel.Click+=(_,_)=>{if(Current())CloseCoord110(true);};
            var place=PanelKey108("落笔",true);place.Name="applyCoordinates110";place.Width=74;
            place.Click+=(_,_)=>{if(Current())UpdateCoord110(true);};
            commands.Children.Add(cancel);commands.Children.Add(place);
            stack.Children.Add(commands);
        }
        coordFormR5=stack;
        var layout=new StackPanel{Spacing=7};
        layout.Children.Add(title);layout.Children.Add(stack);
        var content=new ScrollViewer{Content=layout,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
        coordCard110.HorizontalAlignment=HorizontalAlignment.Left;
        coordCard110.Margin=new Thickness(14,12,14,10);
        coordCard110.Child=content;coordCard110.IsVisible=true;
        setting110=false;UpdateCoord110(false);SyncCardR5();SyncWidth81();SyncToolbarEx();
    }
    // Publishing refreshes both the document and the selection. Retain the
    // same controls and caret, then bind subsequent edits to the new revision.
    void StorePath110(CoordEdit110 item,InkPath next,long? action=null,InkPath[]? also=null){
        PathSave("edit",also==null?[next]:[next,..also],[]);
        next=book.Saved813(next);
        int first=item.Start;
        if(action is long t){
            SelectAction(next,t);
            first=Math.Max(0,CornerR5.End(next.Nodes,t)-1);
        }else{
            SelectPath(next);
            if(item.Last<0)road.SelectPartR5(next,first);
        }
        var a=next.Nodes[first];
        coords110=item with{Serial=book.Serial,Key=session.Doc.View.Key,Path=next,Start=first,Action=action,Input=null,
            A=action is long tick?next.ActionPoint(tick):a,
            B=item.B==null?null:next.Nodes[item.Last>=0?item.Last:first+1]};
        if(action!=null&&values110[2]!=null&&coords110.A.Width!=item.A.Width){
            setting110=true;
            try{values110[2].Text=coords110.A.Width.ToString(CultureInfo.InvariantCulture);}
            finally{setting110=false;}
        }
        refreshToolsR5?.Invoke();
        syncExR5?.Invoke();syncPointsR5?.Invoke();SyncToolbarEx();
    }
    void UpdateCoord110(bool commit,bool keepOpen=false){
        if(setting110||writingCoord110||coords110 is not {} item)return;
        ResetCoordSave110();
        if(!CoordLive110(item)){SyncCardR5();return;}
        bool custom=item.Path?.Pen is "line" or "crush";
        var info=coordInfo110;
        info.Foreground=SkySoft109;
        if(item.Locked){info.Text="原谱受保护，只读";return;}
        foreach(var input in values110)
            if(input!=null&&input.Classes.Remove("invalid813"))input.BorderBrush=Brush("#49647D");
        bool auto=item.Input is not {Place:true};
        invalidCoord110=false;
        if(auto){coordStatus110.Text="输入即保存";coordStatus110.Foreground=Soft;}
        writingCoord110=auto&&commit;
        try{
            PenNode ReadSite(int i,PenNode n){
                try{
                    return AirUnits110.Read(n,values110[i].Text,values110[i+1].Text,values110[i+2]?.Text,
                        values110[i+3]?.Text,item.Sky,custom,item.Path?.Pen=="line",item.Input is {Place:true},road.Grid91);
                }catch(Center813.Invalid ex){
                    string which=item.B==null?"":i==0?"起点":"终点";
                    throw new Center813.Invalid(ex.Field+i,which+ex.Message);
                }
            }
            long? targetAction=null;
            if(item.Action is long action&&item.Path is {} line){
                targetAction=AirUnits110.Tick(values110[0].Text);
                int width=Center813.Width(values110[2].Text);
                bool resized=width!=item.A.Width;
                if(resized&&line.Pen=="airhold"&&road.Grid91.X(line.Nodes[0].AxisX,width) is {} issue)
                    throw new Center813.Invalid(2,issue);
                var hits=SkyChange109.Hits(line);
                var actions=(item.Input!=null?hits.Append(targetAction.Value):hits.Select(t=>t==action?targetAction.Value:t)).OrderBy(t=>t).ToArray();
                var changed=line.WithHits81(actions,action,targetAction,resized?width:null);
                if(resized&&line.Pen=="airhold")
                    changed=changed with{Nodes=line.Nodes.Select(n=>n.ResizeRail81(width,true)).ToArray()};
                changed.Validate();
                var site=changed.ActionPoint(targetAction.Value);
                string position=$"中心 X {AirUnits110.Number(site.AxisX)}   ·   Z {AirUnits110.Number(site.HeightZ)}";
                var widthIssue=road.Grid91.X(site.AxisX,site.Width);
                if((widthIssue??(line.Pen=="line"?road.Grid91.Z(site.HeightZ):null)) is {} issueAction){
                    if(resized&&widthIssue!=null||targetAction!=action||item.Input is {Place:true})
                        throw new Center813.Invalid(resized&&widthIssue!=null?2:0,issueAction);
                    info.Text=issueAction;info.Foreground=Amber;
                }else info.Text=position+"\n"+(line.Pen=="airhold"?"整条 Air Hold 同步改宽，中心不变。":"X / Z 跟随线段，键宽仅影响当前 Action。");
                if(!commit){
                    if(auto&&(targetAction!=action||resized))QueueCoord110(changed);
                    return;
                }
                if(!auto){PathSave("edit",[changed],[]);SelectAction(changed,targetAction.Value);}
                else if(targetAction!=action||resized)StorePath110(item,changed,targetAction);
            }else{
                var a=ReadSite(0,item.A);
                bool blank=item.Input is {BlankTail:true}&&string.IsNullOrWhiteSpace(values110[4].Text)&&
                    (item.Path?.Pen=="airhold"||string.IsNullOrWhiteSpace(values110[5].Text)&&string.IsNullOrWhiteSpace(values110[7]?.Text));
                PenNode? b=!blank&&item.B is {} old?ReadSite(4,old):null;
                string? legacy=Center813.Review(a,custom)??(b is {} endpoint?Center813.Review(endpoint,custom):null);
                static bool Outside(PenNode n)=>n.LaneX<0||n.LaneX+n.Width>16||
                    (n.Width==0&&n.AxisX is 0 or 16)||n.Z is {} z&&!MargreteGrid.TryHeight(z,out _);
                if(Outside(a)||b is {} extra&&Outside(extra)){
                    info.Text="自定义坐标可存入 .astudio，Margrete 无法表示此位置。";info.Foreground=Amber;
                }else if(legacy!=null){
                    info.Text="工程保留原值 · "+legacy;info.Foreground=Amber;
                }
                else if(custom){
                    static string H(PenNode n)=>AirUnits110.Number(AirUnits110.ToChuni(n.HeightZ));
                    static string Pair(PenNode a,PenNode? b,Func<PenNode,string> read)=>read(a)+(b is {} end?" → "+read(end):"");
                    info.Text="Margrete Z   "+Pair(a,b,n=>AirUnits110.Number(n.HeightZ))+
                              "     ·     C2S H   "+Pair(a,b,H);
                }else info.Text="中心 X   ·   偶数宽填整数，奇数宽填半格";
                if(item.Input is {Place:true} pending){
                    ApplyInput110(item,pending,a,b,commit);if(!commit)return;
                }else if(item.Path is {} path){
                    var withInterval=ReadCrushIntervalR8(path);
                    if(!EditPartFieldsR5(item,withInterval,a,b,commit)){
                        var changed=AirUnits110.Edit(withInterval,item.Start,a,b,bend110,item.Last);
                        var before=item.Input?.Editing?.Shape??path;
                        if(!ReferenceEquals(before,path)&&Center813.PathChange(before,changed) is {} blocked)
                            throw new InvalidDataException(blocked);
                        if(before.CrushInterval!=changed.CrushInterval||
                           !before.Nodes.SequenceEqual(changed.Nodes)&&(commit||!path.Nodes.SequenceEqual(changed.Nodes))){
                            if(!commit){QueueCoord110(changed);return;}
                            StorePath110(item,changed);
                        }
                    }
                }else if(a!=item.A){
                    var shape=session.Doc.View.Items[item.Row].Reference!.Short;
                    // An off-road edit usually needs only a project-layer delta.
                    // Retain the existing native lane to avoid inventing a
                    // collision with an unrelated key parked at the edge.
                    if(a.LaneX<0||a.LaneX+a.Width>16){
                        int anchor=Math.Min(shape.X,16-a.Width);
                        a=a with{X=anchor,CenterX=a.AxisX};
                    }
                    var request=SetShort110(shape,a.X,a.Width,a.Tick);
                    bool native=a.X!=shape.X||a.Width!=shape.Width||a.Tick!=shape.Tick;
                    if(native){
                        var allowed=StageRouter.Control.Can(item.Key,request);
                        if(!allowed.Enabled)throw new InvalidDataException(allowed.Reason);
                    }
                    if(!commit){
                        road.WidthLeftR6=a.LaneX;
                        road.WidthNote110=(item.Row,shape with{X=a.X,Width=a.Width,Tick=a.Tick});
                        QueueCoord110();return;
                    }
                    if(native)StageCommit(request,item.Key,a);
                    else if(book.NeedsOffsetR6(item.Row,a,out var offset)){
                        if(session.HasUnsaved||checkpoint.StorageFault)checkpoint.Flush();
                        SaveFollowR8(FollowShortR8(item.Row,a),offset,null);
                        AttachPaths();RefreshRoadTools();
                    }
                    coords110=item with{Key=session.Doc.View.Key,Serial=book.Serial,A=a};
                    checkpoint.Flush();
                }
            }
            if(auto&&commit){
                if(item.Path==null&&book.OffsetPendingR6)book.RequireCurrent();
                coordStatus110.Text="已保存";coordStatus110.Foreground=Mint;
            }
        }catch(Exception ex){
            invalidCoord110=true;
            if(ex is Center813.Invalid bad&&values110[bad.Field] is {} problem){
                problem.Classes.Add("invalid813");problem.BorderBrush=Amber;
            }
            info.Text=ex.Message;info.Foreground=Amber;
            if(auto){coordStatus110.Text="未保存";coordStatus110.Foreground=Amber;}
            if(commit&&coords110==null)RoadReport(ex.Message,true);
            else if(commit&&!keepOpen&&coords110==item)(coordInput110??values110[0]).Focus();
            if(keepOpen)RoadReport(ex.Message,true);
            return;
        }finally{writingCoord110=false;if(auto&&commit)SyncWidth81();}
        if(commit&&!keepOpen){
            if(item.Input!=null)CloseCoord110(true);
            else if(road.IsVisible&&IsActive&&!modal&&!closed)road.Focus();
        }
    }
}
