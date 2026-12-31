namespace AStudio;

// Logical coordinates throughout. Only the inside of the key is actionable.
// The centre stays available for movement even when a key spans a single lane.
internal sealed partial class InputRouter
{
    internal int ResizeEdge=>active?.Edge??0;
    static int Side(Viewport pane,Item note,double x){
        if(note.Reference is not {} r||r.Short.Kind==Variant.Flick)return 0;
        double left=pane.X(note.X),right=pane.X(note.X+note.Width);
        double band=Math.Min(7*pane.DpiScale,(right-left)*.235);
        if(x<left||x>=right)return 0;
        return x-left<=band?-1:right-x<=band?1:0;
    }
    internal int HoverSide(Viewport view,CanvasPixel pixel){
        if(mode!=EditMode.Canvas||Captured||Tool is not (EditTool.Select or EditTool.Width)||
           Control.Pattern!=null||!view.Contains(pixel))return 0;
        var frame=doc.View;
        if(!view.Matches(frame.Key))return 0;
        try{
            var p=view.GesturePoint(frame,pixel,7);
            return Side(view,GestureTarget(frame,p,view,pixel.Y),pixel.X);
        }catch(ChartEditException ex)when(ex.Code is "MISS" or "AMBIGUOUS"){}
        return 0;
    }
    static ChartPoint EdgePoint(Gesture g,Viewport pane,CanvasPixel pixel){
        var note=g.Hit!;
        int dx=checked((int)Math.Round((pixel.X-g.PressX)/pane.LaneWidth,MidpointRounding.AwayFromZero));
        int x=note.X,end=x+note.Width;
        // Width is never negative or zero. The grabbed edge stops at one
        // lane and cannot cross the opposite edge or the playfield boundary.
        int lane=g.Edge<0?Math.Clamp(x+dx,0,end-1):Math.Clamp(end+dx,x+1,16)-1;
        return new(note.Tick,lane);
    }
}
