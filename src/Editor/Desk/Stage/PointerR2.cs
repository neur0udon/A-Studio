using Avalonia;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // A note's elevation affects only its drawing. A new note always reads
    // its clock from the same floor as the visible measure and beat marks.
    bool FloorSnapR2(SightPlane p,PerspectiveData data,Point pointer,bool allowRow,out ChartPoint result){
        result=default;
        if(pointer.X<0||pointer.Y<0||pointer.X>=p.Width||pointer.Y>=p.Height||
            !double.IsFinite(pointer.X+pointer.Y))return false;
        if(!Rolling&&pointer.Y>=p.NearY-1.5&&pointer.Y<=p.NearY+Math.Min(10,p.GroundHeight(1)*.5)){
            long now=data.Grid.Snap(p.Start,session.Divisions);
            if(Math.Abs(now-p.Start)<1e-7){
                // Accept both halves of the visible judge stripe. On a dense
                // grid honour a different actual row above the stripe first.
                if(pointer.Y<p.NearY&&PerspectiveGeometry.TrySnap(p,data.Grid,pointer,0,session.Divisions,out var closer)&&
                    closer.Tick>now){result=closer;return true;}
                return PerspectiveGeometry.TrySnap(p,data.Grid,new Point(pointer.X,p.NearY),0,session.Divisions,out result);
            }
        }
        if(!Rolling&&allowRow&&data.GroundRowAt110(p,pointer,out result))return true;
        return PerspectiveGeometry.TrySnap(p,data.Grid,pointer,0,session.Divisions,out result);
    }
    internal long? MarkedFloorR2 {get;private set;}
    // The pointer chooses a row on the floor. Both the ghost and the final
    // Action use the selected path's own eased X and Z at that single tick.
    void GroundActionR2(SightPlane p,Point at,InkPath owner){
        if(!FloorSnapR2(p,road.Data!,at,false,out var spot)){
            pathBlock="请在地面拍线上选择 Action 时间。";return;
        }
        long when=spot.Tick;
        if(when<=owner.First||when>owner.Last){
            cachedBar110=null;
            pathBlock="请选择所选线起点之后、尾端以内的拍点。";return;
        }
        if(Array.BinarySearch(SkyChange109.Hits(owner),when)>=0){
            cachedBar110=null;
            pathBlock="这条线在此拍已有 Action。";return;
        }
        if(Center813.Review(owner.ActionPoint(when),true) is {} issue){
            cachedBar110=null;pathBlock="Action · "+issue;return;
        }
        actionTip=when;proposal=owner;
        road.PlacementInfo=$"Action  ·  {when} t";
    }

    PenNode? FixedFaceR2(){
        if(!CanEditRoad||!road.Air||RoadWheel||!AirBrushAvailableR5||sliceEdit!=null||sliceTick!=null||
            pathBlock!=null||!IsSky(roadTool)||roadTool=="airhold"||PlanePen109(roadTool))return null;
        if(ChoosingBeatR3&&beatHint!=null)return null;
        if(roadGhost is {Kind:Variant.AirUC,Valid:true} g)return new PenNode(g.Tick,g.X,g.Width).WithLaneR6(GhostLaneR6(g.X,g.Width),g.Width);
        if(brushHover is {Kind:Variant.AirUC,Valid:true} h&&h.Plane==road.Plane)return new(h.Tick,h.X,h.Width);
        if(tip is {} n&&proposal is {} path&&(ArrowGlyph.Valid(path.Pen)||path.Pen=="crush"))return n;
        if(actionTip is long t&&proposal is {} line){
            var site=line.ActionPoint(t);
            return PenNode.Line(t,site.AxisX,site.HeightZ);
        }
        return null;
    }

    static readonly Pen R2Row=new(Brush("#FF7DFFE3"),1.7),R2Anchor=new(Brush("#FFF3FEFF"),2.1),
        FootShadowR2=new(Brush("#D6071726"),5),FootLineR2=new(Brush("#FF72FBE2"),2.8);
    // Arrow tips tilt away from the cursor. Show the actual occupied lanes
    // on the selected beat, including when that beat is the gold judge line.
    static void PaintFootR2(DrawingContext g,SightPlane p,PenNode n){
        var c=p.Project(n.Tick,n.AxisX);
        if(n.Width>0){
            var l=p.Project(n.Tick,n.LaneX);var r=p.Project(n.Tick,n.LaneX+n.Width);
            g.DrawLine(FootShadowR2,l,r);
            g.DrawLine(FootLineR2,l,r);
            var cap=new Vector(0,4.5);
            g.DrawLine(R2Anchor,l-cap,l+cap);
            g.DrawLine(R2Anchor,r-cap,r+cap);
        }
        g.DrawEllipse(FootLineR2.Brush,FootShadowR2,c,2,2);
        g.DrawEllipse(R2Anchor.Brush,null,c,2.2,2.2);
    }
    void PaintSnapR2(DrawingContext g,SightPlane p){
        MarkedFloorR2=null;
        if(!(CanEditRoad||Rolling&&DrawingAirR3)||RoadWheel||!AirBrushAvailableR5||!road.Air||!IsSky(roadTool)||pathBlock!=null)return;
        long? time=sliceTick??beatHint??actionTip??tip?.Tick??roadGhost?.Tick??brushHover?.Tick;
        if(time is not long t||t<p.Start||t>p.Far)return;
        MarkedFloorR2=t;
        var a=p.Project(t,0);var b=p.Project(t,16);
        if(floorStamp814 is not {Lane:not null} marked||marked.Tick!=t)g.DrawLine(R2Row,a,b);
        foreach(var v in new[]{a,b}){
            double dir=v==a?-1:1;
            var pt=v+new Vector(dir*8,0);
            g.DrawLine(R2Anchor,v+new Vector(dir*3,-4),pt);
            g.DrawLine(R2Anchor,pt,v+new Vector(dir*3,4));
        }
        if((FixedFaceR2()??tip) is {} n&&n.Tick==t)PaintFootR2(g,p,n);
        PaintFloorAimR3(g,p);
    }
}
