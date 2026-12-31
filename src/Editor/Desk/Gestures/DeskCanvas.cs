using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AStudio;

// These viewport operations are also used by the headless checks. No input
// source, screen or Avalonia rendering service is needed to run them.
internal static class DeskMotion
{
    internal const long Limit=1_000_000_000;
    internal static bool Fits(double w,double h)=>
        w>=209&&h>=97&&double.IsFinite(w)&&double.IsFinite(h);
    internal static double Origin(long tick,double range)=>Math.Clamp(tick-range/3,0,Limit-range);
    internal static double ZoomY(Viewport view,ChartPoint? at)=>
        at is {} c&&c.Tick>=view.Origin&&c.Tick<=view.Far
            ?view.Y(c.Tick):view.Bottom-(view.Bottom-view.Top)/3;
    internal static Viewport Wheel(Viewport view,double delta,double y,bool zoom)=>
        zoom?view.Zoom(Math.Pow(1.25,Math.Clamp(delta,-8,8)),Math.Clamp(y,view.Top,view.Bottom))
            :view.Scroll(delta*view.Range/12);
}

// Avalonia reports both Bounds and pointer positions in logical pixels. Feed
// those directly into the A04 math, and never scale the input a second time.
internal sealed partial class DeskCanvas : Control
{
    static readonly IBrush Surface=new SolidColorBrush(Color.Parse("#101924"));
    static readonly IBrush BoxFill=new SolidColorBrush(Color.Parse("#263FE3D3"));
    static readonly Pen BoxLine=new(new SolidColorBrush(Color.Parse("#86FFF2")),1.2);
    static readonly IBrush CutFill=new SolidColorBrush(Color.Parse("#2EFFAB60"));
    static readonly Pen CutLine=new(new SolidColorBrush(Color.Parse("#FFD187")),1.4);
    static readonly Pen BlockLine=new(new SolidColorBrush(Color.Parse("#FF8079")),2.4);
    readonly DeskSession session;
    Viewport? pane;
    internal double? PlaybackTick;
    internal bool InMotion;
    static readonly Pen PlayLine=new(new SolidColorBrush(Color.Parse("#FFDC78")),1.5);
    internal DeskOverview? Timeline {get;set;}
    sealed record Grab(IPointer Pointer,ulong Time,InputRouter Router,RevisionKey Key,
        Viewport Pane,double Scale,long Token,ChartPoint? BoxStart,long? SelectedTick,bool Subtract);
    Grab? grab;
    static readonly Lazy<Cursor> EdgeCursor=new(()=>new Cursor(StandardCursorType.SizeWestEast));
    void EdgeHint(bool edge){
        if(edge){if(Cursor!=EdgeCursor.Value)Cursor=EdgeCursor.Value;}
        else if(Cursor!=null)Cursor=null;
    }
    internal event Action? GestureChanged;
    internal Func<Viewport,CanvasPixel,bool>? RequestNote;
    ChartPoint? boxEnd;
    CanvasPixel boxPixel0,boxPixel1;
    CanvasPixel? blockedPointer;
    bool Pinned=>session.CursorPinned;
    double Scale=>TopLevel.GetTopLevel(this)?.RenderScaling??1;

    readonly Func<bool>? dismissDraft;
    internal DeskCanvas(DeskSession session,Func<bool>? dismissDraft=null){
        this.session=session;
        this.dismissDraft=dismissDraft;
        Focusable=true;
        ClipToBounds=true;
        PointerExited+=(_,_)=>{SetBrushPointer(null);if(grab==null)EdgeHint(false);};
        session.ChangedDocument+=()=>SetBrushPointer(null);
        SetupTools();
        PointerPressed+=Down;
        PointerMoved+=Motion;
        PointerReleased+=Up;
        PointerWheelChanged+=Wheel;
        PointerCaptureLost+=(_,e)=>{
            if(grab?.Pointer==e.Pointer){
                ResetGesture();
                session.Notify("指针捕获中断，已取消未提交的手势");
            }
        };
        LostFocus+=(_,_)=>ResetGesture();
        DetachedFromVisualTree+=(_,_)=>ResetGesture();
        SizeChanged+=(_,_)=>{ResetGesture();pane=null;InvalidateVisual();};
    }

    // InputRouter identifies a gesture by its original immutable viewport.
    // Repaints alone must not replace it. Rebuild on resize, pan or track change.
    Viewport? Current(){
        double w=Bounds.Width,h=Bounds.Height;
        if(!DeskMotion.Fits(w,h))return null;
        var doc=session.Doc;
        double origin=Timeline?.VisualOrigin??session.Origin;
        if(pane==null||!pane.Matches(doc.View.Key)||pane.Width!=w||pane.Height!=h
            ||pane.Range!=session.Range)
            pane=new Viewport(doc,w,h,1,origin,session.Range);
        else if(pane.Origin!=origin)pane=pane.AtOrigin(origin);
        return pane;
    }

    public override void Render(DrawingContext dc){
        base.Render(dc);
        dc.DrawRectangle(Surface,null,new Rect(Bounds.Size));
        if(Current() is not {} view)return;
        var frame=session.Doc.View;
        var router=session.Router;
        var target=BrushTarget(view);
        DeskPaint.Draw(dc,view,frame,router.Control,InMotion?null:target??Timeline?.VisualCursor??session.Cursor,session.Divisions,
            router.Tool,session.Kind,session.Width,ShowGrid,target);
        if(PlaybackTick is {} tick&&Timeline?.Dragging!=true&&tick>=view.Origin&&tick<=view.Far){
            double y=view.Y(tick);
            dc.DrawLine(PlayLine,new Point(view.Left-7,y),new Point(view.Right+7,y));
            dc.DrawEllipse(PlayLine.Brush,null,new Point(view.Left-9,y),3.8,3.8);
        }
        if(WheelActive){PaintWheel(dc);return;}
        if(Timeline?.Dragging!=true&&session.Viewing is {} viewMark)GuidePaint.Draw(dc,view,viewMark);
        if(grab is not {} g||g.Pane!=view||g.Router!=router||g.Key!=frame.Key||!router.Captured)return;
        if(blockedPointer is {} at && router.DragBlockReason!=null){
            // The conflicted lane can belong to any member of the moving group.
            // Mark the pointer and give the exact lane and tick in the status bar.
            double x=at.X+14,y=at.Y-14;
            dc.DrawLine(BlockLine,new Point(x-5,y-5),new Point(x+5,y+5));
            dc.DrawLine(BlockLine,new Point(x-5,y+5),new Point(x+5,y-5));
        }
        if(g.BoxStart==null||boxEnd==null)return;
        double y0=Math.Max(boxPixel0.Y,boxPixel1.Y),y1=Math.Min(boxPixel0.Y,boxPixel1.Y);
        double x0=Math.Min(boxPixel0.X,boxPixel1.X),x1=Math.Max(boxPixel0.X,boxPixel1.X);
        if(Math.Max(x1-x0,y0-y1)<3*view.DpiScale)return;
        using(dc.PushClip(new Rect(view.Left,view.Top,view.Right-view.Left,view.Bottom-view.Top))){
            dc.DrawRectangle(g.Subtract?CutFill:BoxFill,g.Subtract?CutLine:BoxLine,new Rect(x0,y1,Math.Max(1.2,x1-x0),Math.Max(1.2,y0-y1)));
        }
    }

    internal void ResetGesture(){
        SetBrushPointer(null);
        CancelWheel();
        EdgeHint(false);
        var g=grab;
        if(g==null)return;
        // Clearing first makes a synchronous CaptureLost from Capture(null) harmless.
        grab=null;boxEnd=null;blockedPointer=null;
        g.Router.LoseCapture(g.Token);
        if(g.Pointer.Captured==this)g.Pointer.Capture(null);
        GestureChanged?.Invoke();
        InvalidateVisual();
    }

    void Fail(Exception e){
        ResetGesture();
        session.Error(e);
    }
    CanvasPixel Pixel(PointerEventArgs e){
        var p=e.GetPosition(this);
        return new CanvasPixel(p.X,p.Y);
    }
    void CursorAt(Viewport view,CanvasPixel pixel,bool anchor,bool strict=false){
        ChartPoint point;
        try{point=view.Point(pixel,session.Divisions);}
        catch(ChartEditException ex)when(ex.Code=="BOUNDS"&&!strict&&view.Contains(pixel)&&session.Router.Tool!=EditTool.Place){
            session.Cursor=null;
            if(anchor)session.Router.ClearAnchor();
            InvalidateVisual();return;
        }
        if(anchor)session.Router.Anchor(point);
        if(session.Cursor==point)return;
        session.Cursor=point;
        InvalidateVisual();
    }

    void Down(object? sender,PointerPressedEventArgs e){
        SetBrushPointer(null);
        if(Timeline?.Dragging==true)return;
        if(grab!=null||session.Router.Captured)return;
        var props=e.GetCurrentPoint(this).Properties;
        if(WheelEngaged){e.Handled=true;return;}
        if(InvokeWheel(e,props)){StartWheel(e);return;}
        if(!props.IsLeftButtonPressed&&!props.IsRightButtonPressed)return;
        if(props.IsRightButtonPressed&&(props.IsLeftButtonPressed||props.IsMiddleButtonPressed||
           (e.KeyModifiers!=KeyModifiers.Control&&e.KeyModifiers!=KeyModifiers.Alt))){
            e.Handled=true;return;
        }
        try{
            if(Current() is not {} view)return;
            var pixel=Pixel(e);
            if(!view.Contains(pixel))return;
            e.Handled=true;
            Focus();
            if(Current()!=view)return;
            if(session.EndViewing(false)&&!props.IsRightButtonPressed){
                session.Notify("已退出历史查看，选区未变。再次点击可开始编辑。");
                return;
            }
            // Removing the preview changes the viewport height. The original
            // pointer position must never turn into a write in the new layout.
            if(!props.IsRightButtonPressed&&dismissDraft?.Invoke()==true){
                session.Notify("已取消预览，选区未变。再次点击可开始编辑。");
                return;
            }
            var r=session.Router;
            var key=session.Doc.View.Key;
            bool refine=(e.KeyModifiers&KeyModifiers.Control)!=0&&r.Tool is EditTool.Select or EditTool.Box;
            bool append=!refine&&(e.KeyModifiers&KeyModifiers.Shift)!=0;
            if(props.IsRightButtonPressed&&e.KeyModifiers==KeyModifiers.Control&&
               RequestNote?.Invoke(view,pixel)==true)return;
            session.ReleaseAnchor();
            CursorAt(view,pixel,true,props.IsRightButtonPressed);
            if(props.IsRightButtonPressed){
                if(session.Cursor is {} anchor)session.PinPlacement(anchor);
                session.Notify($"右键锚点 · tick {session.Cursor?.Tick} · X {session.Cursor?.Lane:D2}　粘贴对齐首选键，移动对齐最早时刻和最左轨");
                return;
            }
            bool automaticBox=false;
            long token;long? selectedTick;
            int previous=r.Control.Selection.Length;
            try{token=refine?r.RefinePixel(key,view,pixel,out selectedTick):r.BeginPixel(key,view,pixel,out selectedTick,append);}
            catch(ChartEditException ex)when(ex.Code=="MISS"&&r.Tool==EditTool.Select){
                selectedTick=null;
                token=r.BeginEmptyBox(key,view,pixel,append,refine);
                automaticBox=token!=0;
            }
            if(token==0){
                if((append||refine)&&selectedTick is long exact){
                    session.LocatedAt(exact);
                    int count=r.Control.Selection.Length;
                    string msg=refine?(count<previous?"已取消选中一枚 · ":"已追加一枚 · "):"";
                    session.Notify($"{msg}已选 {count} 个对象 · 定位 tick {exact}");
                }
                return;
            }
            boxEnd=automaticBox||r.Tool==EditTool.Box?view.Point(pixel):null;
            boxPixel0=boxPixel1=pixel;
            grab=new(e.Pointer,e.Timestamp,r,key,view,Scale,token,boxEnd,selectedTick,refine);
            if(automaticBox&&!refine)session.Notify(append?"追加框选 · Esc 取消":"拖动框选 · 松开完成，Esc 取消");
            if(r.ResizeEdge!=0){
                EdgeHint(true);
                session.Notify(r.ResizeEdge<0?"拖动左边缘 · 固定右端 · Esc 取消":"拖动右边缘 · 固定左端 · Esc 取消");
            }
            if(refine)session.Notify("扣除选区 · 松开只取消框内选择，Esc 保留原选区");
            e.Pointer.Capture(this);
            GestureChanged?.Invoke();
            if(e.Pointer.Captured!=this){ResetGesture();session.Notify("未取得指针，已取消手势");}
            InvalidateVisual();
        }catch(Exception ex){Fail(ex);}
    }

    void Motion(object? sender,PointerEventArgs e){
        if(InMotion)return;
        if(WheelEngaged){TrackWheel(e,false);return;}
        if(Timeline?.Dragging==true)return;
        if(grab!=null){Drag(e,false);return;}
        TrackBrushPointer(e);
        if(Current() is {} hover)
            EdgeHint((e.KeyModifiers&(KeyModifiers.Shift|KeyModifiers.Control))==0&&
                session.Viewing==null&&session.Router.HoverSide(hover,Pixel(e))!=0);
        if(session.Router.Captured||Pinned||session.EnteringPoint||session.Viewing!=null)return;
        try{
            if(Current() is not {} view)return;
            var pixel=Pixel(e);
            if(view.Contains(pixel))CursorAt(view,pixel,true);
        }catch(Exception ex){Fail(ex);}
    }
    void Up(object? sender,PointerReleasedEventArgs e){
        if(toolGrab is {} wheel){
            if(e.InitialPressMouseButton==wheel.Button)TrackWheel(e,true);
            else e.Handled=true;
            return;
        }
        if(e.InitialPressMouseButton==MouseButton.Left)Drag(e,true);
    }
    void Drag(PointerEventArgs e,bool release){
        if(grab is not {} g||g.Pointer!=e.Pointer||e.Timestamp<g.Time)return;
        e.Handled=true;
        try{
            var pixel=Pixel(e);
            if(g.Router.ResizeEdge!=0&&pixel.X==g.Pane.Right)pixel=pixel with{X=Math.BitDecrement(g.Pane.Right)};
            if(g.Router!=session.Router||g.Key!=session.Doc.View.Key||Current()!=g.Pane||
               g.Scale!=Scale||!g.Router.Captured||g.Pointer.Captured!=this||
               !g.Pane.Contains(pixel)||(!release&&!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)){
                ResetGesture();
                session.Notify("手势已取消，未提交更改");
                return;
            }
            CursorAt(g.Pane,pixel,false);
            if(g.BoxStart!=null){boxEnd=g.Pane.Point(pixel);boxPixel1=pixel;}
            if(!release){
                var previous=g.Router.DragBlockReason;
                var previousPreview=g.Router.Control.Preview;
                if(!g.Router.UpdatePixel(g.Token,g.Pane,pixel)){ResetGesture();return;}
                var reason=g.Router.DragBlockReason;
                blockedPointer=reason==null?null:pixel;
                if(g.Router.ResizeEdge!=0&&reason==null&&g.Router.Control.Preview is [{After:{} shape}]&&
                   (previous!=null||previousPreview.Length!=1||previousPreview[0].After!=shape))
                    session.Notify($"预览改宽  ·  Tick {shape.Tick}  ·  X{shape.X:D2}  ·  宽 {shape.Width}  ·  松开提交");
                else if(g.Router.ResizeEdge!=0&&reason==null&&!previousPreview.IsEmpty&&g.Router.Control.Preview.IsEmpty)
                    session.Notify("已回到原宽度，松开不产生历史。");
                else if(reason==null&&g.Router.ResizeEdge==0&&g.BoxStart==null&&
                    previousPreview.IsEmpty&&!g.Router.Control.Preview.IsEmpty)
                    session.Notify($"移动预览  ·  {g.Router.Control.Preview.Length} 个物件  ·  松开提交");
                else if(previous!=reason){
                    if(reason!=null)session.Notify(reason+"。可继续拖动，在此松开会取消。");
                    else session.Notify(g.Router.Control.Preview.IsEmpty?"已回到原位。":"当前位置可用，松开可提交。");
                }
                InvalidateVisual();
                return;
            }
            bool accepted=g.Router.EndPixel(g.Token,g.Pane,pixel);
            ResetGesture();
            if(accepted)CursorAt(g.Pane,pixel,true);
            var after=session.Doc.View;
            // Navigation follows the actual row. Hover/paste keep their own snapped cursor.
            if(accepted&&after.Key==g.Key&&g.SelectedTick is long exact){
                session.LocatedAt(exact);
                session.Notify($"已选 {g.Router.Control.Selection.Length} 个对象 · 定位 tick {exact}");
                return;
            }
            session.Notify(!accepted?"手势已取消":
                g.Subtract?$"已扣除选框内物件 · 仍选中 {g.Router.Control.Selection.Length} 项":
                after.Key!=g.Key?$"已提交修订 {after.Key.Revision}":
                $"已选 {g.Router.Control.Selection.Length} 个对象");
        }catch(Exception ex){Fail(ex);}
    }

    internal void FinishTimeline(long? target,double origin){
        session.RequireReady();
        if(target is long tick){LocateViewport(tick,null,false,origin);return;}
        if(origin==session.Origin)return;
        session.EndViewing(false);
        session.Origin=origin;
        if(!Pinned)session.ClearLocation();
        session.Notify($"可见范围 {Math.Ceiling(origin):0} – {Math.Floor(origin+session.Range):0} tick");
    }
    internal void Jump(long tick,int? lane=null,bool command=false)=>LocateViewport(tick,lane,command,null);
    void LocateViewport(long tick,int? lane,bool command,double? origin){
        session.RequireReady();
        session.FinishEntry(!command);
        session.JumpTo(tick,lane,dismissDraft);
        if(origin is double visible)session.Origin=visible;
        session.Notify($"已定位到 tick {tick}"+(lane==null?"":$"　·　已锁定 X {lane:D2}，精确粘贴和移动按最早时刻和最左轨对齐"));
        InvalidateVisual();
    }
    internal void Zoom(double factor){
        if(Current() is not {} view)return;
        ApplyView(view.Zoom(factor,DeskMotion.ZoomY(view,session.Cursor)),null);
    }
    void Wheel(object? sender,PointerWheelEventArgs e){
        if(WheelEngaged){e.Handled=true;return;}
        if(Timeline?.Dragging==true)return;
        if(!double.IsFinite(e.Delta.Y)||e.Delta.Y==0)return;
        try{
            if(Current() is not {} view)return;
            e.Handled=true;
            var pixel=Pixel(e);
            var next=DeskMotion.Wheel(view,e.Delta.Y,pixel.Y,(e.KeyModifiers&KeyModifiers.Control)!=0);
            SetBrushPointer(pixel);
            ApplyView(next,pixel);
        }catch(Exception ex){Fail(ex);}
    }
    void ApplyView(Viewport next,CanvasPixel? pixel){
        if(grab!=null||session.Router.Captured||!session.Router.Control.Preview.IsEmpty)return;
        pane=next;
        session.Origin=next.Origin;session.Range=next.Range;
        if(!Pinned)session.ClearLocation();
        if(!Pinned&&!session.EnteringPoint&&pixel is {} p&&next.Contains(p))CursorAt(next,p,true);
        session.Notify($"可见范围 {Math.Ceiling(next.Origin):0} – {Math.Floor(next.Far):0} tick");
        InvalidateVisual();
    }
}
