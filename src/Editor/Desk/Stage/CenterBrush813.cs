using Avalonia;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // Round only pointer gestures. An odd-width key is centred between two
    // lanes, so rounding its left edge keeps both boundaries representable.
    static int NearestLeft813(double axis,int width)=>
        Math.Clamp((int)Math.Floor(axis-width*.5+.5+1e-9),0,16-width);
    // Reuse the original projected coordinate when a fill endpoint changes width.
    static double BrushAxis93(SightPlane plane,Point at,long tick)=>
        (at.X-plane.Project(tick,0).X)*16/(plane.Across*plane.Scale(tick));
    int BrushLeft813(SightPlane plane,Point at,ChartPoint spot){
        double axis=BrushAxis93(plane,at,spot.Tick);
        return road.FloorLeft91(axis,roadWidth)??NearestLeft813(axis,roadWidth);
    }
    static string BrushX813(double axis)=>"中心 X "+AirUnits110.Number(axis);

    PenNode? OriginalSlice813=>sliceEdit is {} edit&&!inserting109?edit.Shape.Nodes[edit.Node]:null;
    PenNode SlideEdge813(PenNode point){
        if(road.Grid91.X(point.AxisX,0)==null||OriginalSlice813?.AxisX==point.AxisX)return point;
        return road.SnapX91(point.AxisX,0) is {} x?point.AtCenter(x,0):point;
    }
    string? PlaneProblem813(PenNode point)=>road.Grid91.Moved(OriginalSlice813,point,
        (sliceEdit?.Shape.Pen??roadTool) is "line" or "crush");
}
