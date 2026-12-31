using Avalonia.Input;

namespace AStudio;

internal sealed partial class DeskCanvas
{
    // A typed or right-click anchor can stay pinned while the brush moves.
    // Keep pointer presence separate from the persistent paste target.
    CanvasPixel? brushPointer;
    internal void SetBrushPointer(CanvasPixel? at){
        if(brushPointer==at)return;
        brushPointer=at;
        if(session.Router.Tool==EditTool.Place)InvalidateVisual();
    }
    void TrackBrushPointer(PointerEventArgs e){
        var pt=e.GetCurrentPoint(this);
        var props=pt.Properties;
        if(e.Pointer.Type!=PointerType.Mouse||props.IsLeftButtonPressed||props.IsRightButtonPressed||
           props.IsMiddleButtonPressed||e.KeyModifiers!=KeyModifiers.None){SetBrushPointer(null);return;}
        SetBrushPointer(new CanvasPixel(pt.Position.X,pt.Position.Y));
    }
    internal ChartPoint? BrushTarget(Viewport p){
        if(brushPointer is not {} at||InMotion||WheelEngaged||Timeline?.Dragging==true||
           session.Router.Tool!=EditTool.Place||session.Router.Captured||grab!=null||
           session.Viewing!=null||session.EnteringPoint||session.Router.Control.Pattern!=null||
           !session.Router.Control.Preview.IsEmpty||!p.Contains(at))return null;
        try{
            var point=p.Point(at,session.Divisions);
            return point.Tick>=p.Origin&&point.Tick<=p.Far?point:null;
        }catch(ChartEditException ex)when(ex.Code=="BOUNDS"){return null;}
    }
}
