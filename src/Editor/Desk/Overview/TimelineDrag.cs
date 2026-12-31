using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DeskOverview
{
    // The preview is visual only. The document, bookmarks, pinned paste target and
    // even the last committed viewport remain untouched until the left button goes up.
    sealed record Scrub(IPointer Pointer,ulong Time,InputRouter Router,RevisionKey Key,
        DeskOverviewScale Map,Size Size,double Scale,double Start,double Range,double X,bool Inside);
    Scrub? drag;
    bool moved;
    double projected;
    long? seek;
    readonly Func<bool> prepare;
    readonly Action repaint;
    readonly Action<long?,double> land;
    internal bool Dragging=>drag!=null;
    internal double VisualOrigin=>drag==null?Clock:projected;
    internal ChartPoint? VisualCursor=>drag!=null&&seek is long tick?
        new ChartPoint(tick,session.Cursor?.Lane??8):session.Cursor;
    internal string DragHint{
        get{
            string action=seek is long tick?$"定位  {tick:N0} tick":"平移视野";
            return $"{action}    ·    {Math.Ceiling(VisualOrigin):N0} – {Math.Floor(Math.Min(drag?.Map.End??DeskMotion.Limit,VisualOrigin+chartRange)):N0} tick    ·    松开确认    Esc 取消";
        }
    }
    double Scaling=>TopLevel.GetTopLevel(this)?.RenderScaling??1;
    Rect Thumb(DeskOverviewScale map,double origin){
        double y=Bounds.Height>=36?18:3;
        double x=map.ToX(origin),end=map.ToX(Math.Min(map.End,origin+chartRange));
        double width=Math.Max(3,end-x);
        return new Rect(Math.Min(x,map.Right-width),y,width,Bounds.Height-5-y);
    }
    void Hook(){
        Avalonia.Automation.AutomationProperties.SetName(this,"16 小节平滑跟随播放，单击定位，拖动视野框平移，框外拖动定位，Esc 取消");
        PointerMoved+=(_,e)=>{
            if(Dragging){MoveTo(e,false);return;}
            double x=e.GetPosition(this).X;
            hover=double.IsFinite(x)?x:null;InvalidateVisual();
        };
        PointerExited+=(_,_)=>{if(!Dragging){hover=null;InvalidateVisual();}};
        PointerPressed+=Begin;
        PointerReleased+=(_,e)=>{if(e.InitialPressMouseButton==MouseButton.Left)MoveTo(e,true);};
        PointerCaptureLost+=(_,e)=>{if(drag?.Pointer==e.Pointer)CancelDrag();};
        DetachedFromVisualTree+=(_,_)=>CancelDrag();
        SizeChanged+=(_,_)=>CancelDrag();
        session.ChangedDocument+=CancelDrag;
    }
    void Begin(object? sender,PointerPressedEventArgs e){
        var p=e.GetCurrentPoint(this);
        if(Dragging||e.Handled||p.Properties.PointerUpdateKind!=PointerUpdateKind.LeftButtonPressed||
           !p.Properties.IsLeftButtonPressed||p.Properties.IsRightButtonPressed||
           !double.IsFinite(p.Position.X)||!double.IsFinite(p.Position.Y)||
           Bounds.Width<32||Bounds.Height<20||!new Rect(Bounds.Size).Contains(p.Position))return;
        e.Handled=true;
        try{
            if(!prepare())return;
            var map=Map();
            var handle=Thumb(map,Clock);
            bool inside=handle.Inflate(new Thickness(Math.Max(0,16-handle.Width)*.5,0)).Contains(p.Position);
            drag=new(e.Pointer,e.Timestamp,session.Router,session.Doc.View.Key,map,Bounds.Size,
                Scaling,Clock,chartRange,p.Position.X,inside);
            moved=false;projected=Clock;seek=null;
            e.Pointer.Capture(this);
            MoveTo(e,false);
        }catch(Exception ex){CancelDrag();session.Error(ex);}
    }
    bool Current(Scrub g)=>g.Key==session.Doc.View.Key&&ReferenceEquals(g.Router,session.Router)&&
        !g.Router.Captured&&g.Router.Control.Preview.IsEmpty&&g.Start==Clock&&
        g.Range==chartRange&&g.Size==Bounds.Size&&g.Scale==Scaling&&g.Pointer.Captured==this;
    void MoveTo(PointerEventArgs e,bool release){
        if(drag is not {} g||g.Pointer!=e.Pointer||e.Timestamp<g.Time)return;
        e.Handled=true;
        try{
            var p=e.GetCurrentPoint(this);
            double x=p.Position.X;
            if(!Current(g)||!double.IsFinite(x)||!double.IsFinite(p.Position.Y)||
               (!release&&!p.Properties.IsLeftButtonPressed)){CancelDrag();return;}
            hover=x;
            double dx=x-g.X;
            moved|=Math.Abs(dx)>=3;
            if(g.Inside&&moved){
                // Keep the grabbed point under the pointer. Derive every frame
                // from the same baseline so tiny fractional moves don't accumulate.
                projected=g.Map.RawTick110(g.Map.ToX(g.Start)+dx);
                seek=null;
            }else if(!g.Inside||release){
                seek=g.Map.ToTick(x);
                projected=seek.Value;
            }
            if(!release){InvalidateVisual();repaint();return;}
            var target=seek;
            double origin=projected;
            CancelDrag();
            land(target,origin);
        }catch(Exception ex){CancelDrag();session.Error(ex);}
    }
    internal void CancelDrag(){
        if(drag is not {} g)return;
        drag=null;hover=null;seek=null;moved=false;
        if(g.Pointer.Captured==this)g.Pointer.Capture(null);
        InvalidateVisual();repaint();
    }
}
