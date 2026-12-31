using Avalonia;

namespace AStudio;

internal sealed partial class DesktopWindow {
    PenNode? widthOrigin81,widthDraft81;
    bool freeDraw81;
    bool HorizontalWidth81(Vector delta){
        if(freeDraw81)return false;
        if(widthDraft81!=null)return true;
        if(Math.Abs(delta.Y)>10||Math.Abs(delta.Y)>4&&Math.Abs(delta.X)<Math.Abs(delta.Y)*1.25){
            freeDraw81=true;return false;
        }
        return Math.Abs(delta.X)>=5;
    }
    int SizeAt81(RoadGrab grab,Point at,InkPath owner,long tick,int edge){
        double pitch=grab.Plane.Across*grab.Plane.Scale(tick)/16;
        int step=(int)Math.Round(Math.Clamp((at.X-grab.Start.X)/pitch,-16,16),MidpointRounding.AwayFromZero);
        // A bound key grows symmetrically. Stop at the nearer rail edge.
        return RailWidth91(owner.ActionPoint(tick),step*edge);
    }

    int RailWidth91(PenNode key,int steps){
        var b=road.Grid91;
        double room=Math.Min(key.AxisX-b.Left,b.Right-key.AxisX);
        int limit=Math.Clamp((int)Math.Floor(2*room+1e-8),key.Width,16);
        return Math.Min(key.RailDragWidth81(steps,true),limit-((limit-key.Width)&1));
    }

    // Decide the gesture once. A vertical movement keeps the old drag-to-
    // draw operation. A horizontal movement keeps the pressed beat and Z.
    PenNode? DrawWidth81(RoadGrab grab,Point at){
        if(freeDraw81||grab.Hit!=null||sliceEdit!=null||
            !(StageBrush(grab.Tool,out _)||UsesArrow(grab.Tool)||
              grab.Tool is "slide" or "hold" or "crush" or "airhold"))return null;
        if(widthOrigin81==null){
            var origin=GetNode(grab.Plane,grab.Tool,grab.Start);
            if(origin is not {Width:>0} first){freeDraw81=true;return null;}
            if(grab.Tool is "hold" or "airhold"&&trail is {Nodes.Length:1} hold)
                first=hold.Nodes[0] with{Tick=first.Tick};
            widthOrigin81=first;
        }
        var start=widthOrigin81.Value;
        var delta=at-grab.Start;
        if(!HorizontalWidth81(delta))return null;
        double pitch=grab.Plane.Across*grab.Plane.Scale(start.Tick)/16;
        if(pitch<=0)return null;
        bool left=grab.Start.X<grab.Plane.Project(start.Tick,start.AxisX).X;
        int steps=(int)Math.Round(Math.Clamp(delta.X/pitch,-16,16),MidpointRounding.AwayFromZero);
        int width=Math.Clamp(start.Width+(left?-steps:steps),1,16);
        PenNode next;
        if(grab.Tool=="airhold"&&trail is {Nodes.Length:1}||
            start.CenterX!=null&&grab.Tool=="crush"&&Center813.Review(start,true)==null){
            bool custom=road.XAxis108!=null;
            next=start.ResizeRail81(RailWidth91(start,left?-steps:steps),custom);
        }else if(start.CenterX!=null&&grab.Tool=="crush"){
            next=start.AtCenter(start.AxisX,width);
        }else{
            double edge=left?start.LaneX+start.Width-road.GridLeft108:road.GridRight108-start.LaneX;
            width=Math.Clamp(width,1,Math.Max(1,(int)Math.Floor(edge+1e-8)));
            next=start.WithLaneR6(left?start.LaneX+start.Width-width:start.LaneX,width);
        }
        if(widthDraft81!=next){widthDraft81=next;SyncNumbers();}
        return next;
    }
}
