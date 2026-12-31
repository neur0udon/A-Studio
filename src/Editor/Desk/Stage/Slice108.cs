using Avalonia;
using Avalonia.Media;
namespace AStudio;

internal sealed partial class DesktopWindow {
    // Beat first, then the upright plane. No part of this state is persisted
    // until a complete node has been confirmed.
    long? sliceTick,beatHint;
    // Keep the chosen note centre as a snap target for the entire locked
    // plane, even when the cursor crosses another lane before confirmation.
    PenNode? joinedR6;
    static double RetainR6(double raw,double snapped,double anchor)=>
        Math.Abs(raw-anchor)<=.5&&Math.Abs(raw-anchor)<Math.Abs(raw-snapped)?anchor:snapped;
    Grip? sliceEdit;
    void ClearSlice(){
        seedR3=joinedR6=null;cachedBar110=null;sliceTick=beatHint=null;sliceEdit=null;inserting109=false;
        ClearPathGhost();
    }
    bool ReopenSlice(SightPlane p,Point at){
        return LocateSky109(p,at,true) is {} spot&&EditSection109(spot);
    }
    PenNode? PickSlice110(SightPlane p,Point at,long t){
        if(t<p.Start||t>p.Far||!double.IsFinite(at.X+at.Y))return null;
        var a=p.Project(t,road.GridLeft108,road.GridBase108);
        var b=p.Project(t,road.GridRight108,road.GridTop108);
        double dx=p.Across*p.Scale(t)/16,dy=(p.NearY-p.Horizon)*p.Scale(t)*p.HeightStep;
        double margin=Math.Min(5,Math.Min(dx,dy)*.48);
        if(dx<=0||dy<=0||at.X<a.X-margin||at.X>b.X+margin||at.Y>a.Y+margin||at.Y<b.Y-margin)return null;
        double rawZ=at.Y<=b.Y?road.GridTop108:road.GridBase108+(a.Y-at.Y)/dy;
        double z=road.ZAxis108?.Snap(rawZ)??Math.Clamp(Math.Floor(rawZ+.5+1e-9),0,8);
        double rawAxis=road.GridLeft108+(at.X-a.X)/dx;
        PenNode? origin=sliceEdit is {} change&&!inserting109?change.Shape.Nodes[change.Node]:joinedR6;
        var grid=road.Grid91;
        if(origin is {} old&&grid.Z(old.HeightZ)==null)z=RetainR6(rawZ,z,old.HeightZ);
        bool line=(sliceEdit?.Shape.Pen??roadTool)=="line";
        int width=line?0:inserting109&&sliceEdit is {} add?SkyChange109.Middle(add.Shape,add.Node,t).Width:
            sliceEdit is {} edit?edit.Shape.Nodes[edit.Node].Width:seedR3?.Width??roadWidth;
        if(road.SnapX91(rawAxis,width) is not double centre)return null;
        if(origin is {} keep&&grid.X(keep.AxisX,width)==null)
            centre=RetainR6(rawAxis,centre,keep.AxisX);
        if(line)return PenNode.Line(t,centre,z);
        return new PenNode(t,0,width){Z=z==8?null:z}.WithLaneR6(centre-width*.5,width);
    }
    void PreviewSliceChange(Grip source,PenNode node){
        if(inserting109){
            proposal=SkyChange109.Insert(source.Shape,source.Node,node);
        }else{
            var nodes=(PenNode[])source.Shape.Nodes.Clone();
            var original=nodes[source.Node];
            string pen=source.Shape.Pen;
            nodes[source.Node]=PenCurve.Bend(pen,node,PenCurve.Kind(pen,original)) with{Guide=original.Guide};
            proposal=source.Shape with{Nodes=nodes};
        }
        CheckStroke813(source.Shape,proposal);
    }
    void ApplySliceChange(Grip edit,InkPath next){
        if(Center813.PathChange(edit.Shape,next) is {} issue){RoadReport(issue,true);return;}
        ClearSlice();
        if(!book.Current.Contains(edit.Shape)){RefreshRoad();RoadReport("节点已更改，请重新选择。",true);return;}
        if(!next.Nodes.SequenceEqual(edit.Shape.Nodes))PathSave("edit",[next],[]);
        SelectPath(next);RefreshRoad();
    }
    void PaintSkySlice(DrawingContext g,SightPlane p){
        if(!road.Air||Rolling&&!DrawingAirR3)return;
        if(sliceTick is long t&&t>=p.Start&&t<=p.Far){
            if(FixedSliceR3){
                if((tip??seedR3) is {} fixedNode)road.DrawFixedSectionR3(g,p,fixedNode);
            }else road.DrawSection108(g,p,t,tip??seedR3);
        }else if(beatHint is long b&&pathBlock!=null&&b>=p.Start&&b<=p.Far){
            g.DrawLine(RoadBad,p.Project(b,0),p.Project(b,16));
        }
    }
}

internal sealed partial class PreviewSurface {
    internal bool PickingHeight;
    static readonly IBrush SliceTint=B("77202C3E"),SliceCell=B("396AF6D7");
    static readonly Pen SliceHalf813=new(B("6076B9CA"),.75),SliceMinor=new(B("9B76B9CA"),.95),SliceMajor=new(B("DEF6C36C"),1.15),
        SliceEdge=new(B("FFEFBD64"),1.5),SliceFocus=new(B("FF6BF3D6"),1.7),
        SliceActive=new(B("FFFFFFFF"),2);
    internal SkyAxis108? XAxis108,ZAxis108;
    internal double? SnapX91(double raw,int width){
        if(XAxis108!=null)return XAxis108.SnapCentre(raw,width);
        if(width!=0)return Math.Clamp(Math.Floor(raw-width*.5+.5+1e-9),0,16-width)+width*.5;
        return (Groups==32?HalfCentres91:WholeCentres91).SnapCentre(raw,0);
    }
    // Ground gestures stay on the visible floor. Its parameter card can use
    // the full configured range, including lanes outside the painted road.
    internal int? FloorLeft91(double raw,int width){
        int lo=FloorMin93,hi=FloorMax93-width;
        if(hi<lo)return null;
        return Math.Clamp((int)Math.Floor(raw-width*.5+.5+1e-9),lo,hi);
    }
    internal int FloorMin93=>Math.Max(0,(int)Math.Ceiling(GridLeft108));
    internal int FloorMax93=>Math.Min(16,(int)Math.Floor(GridRight108));
    internal double GridLeft108=>XAxis108?.Min??0;
    internal double GridRight108=>XAxis108?.Max??16;
    internal double GridBase108=>ZAxis108?.Min??0;
    internal double GridTop108=>ZAxis108?.Max??8;
    internal double EditSpan108=>PickingHeight&&XAxis108!=null?
        Math.Max(Math.Abs(GridLeft108-8),Math.Abs(GridRight108-8))+2:8;
    internal double EditTop108=>PickingHeight?GridTop108:8;
    static readonly SkyAxis108 WholeCentres91=SkyAxis108.ParseInput813("0>16/1",16);
    static readonly SkyAxis108 HalfCentres91=SkyAxis108.ParseInput813("0>16/0.5",16);
    static readonly double[] XDefault108=Enumerable.Range(0,17).Select(i=>(double)i).ToArray();
    static readonly double[] XHalf813=Enumerable.Range(0,33).Select(i=>i*.5).ToArray();
    double[] DefaultX813=>Groups==32?XHalf813:XDefault108;
    static Pen SectionPen813(double x)=>x%4==0?SliceMajor:x%1==0?SliceMinor:SliceHalf813;
    static readonly double[] ZDefault108=Enumerable.Range(0,9).Select(i=>(double)i).ToArray();
    internal void DrawSection108(DrawingContext g,SightPlane p,long tick,PenNode? focus){
        SectionTick110=tick;
        double x0=GridLeft108,x1=GridRight108,z0=GridBase108,z1=GridTop108;
        var tl=p.Project(tick,x0,z1);var br=p.Project(tick,x1,z0);
        var rect=new Rect(tl,br);
        SectionCount110++;SectionBounds110=rect;g.DrawRectangle(SliceTint,null,rect);
        if(ShowLines){
            // Thin dense strokes by screen distance. Picking still consults the full arrays.
            double previous=tl.X;
            foreach(double x in XAxis108?.Stops??DefaultX813){
                var top=p.Project(tick,x,z1);
                if(top.X-previous<2.25||br.X-top.X<1)continue;
                SectionLines110++;g.DrawLine(SectionPen813(x),top,p.Project(tick,x,z0));previous=top.X;
            }
            previous=br.Y;
            foreach(double z in ZAxis108?.Stops??ZDefault108){
                var l=p.Project(tick,x0,z);
                if(previous-l.Y<4||l.Y-tl.Y<1)continue;
                SectionLines110++;g.DrawLine(z%4==0?SliceMajor:SliceMinor,l,p.Project(tick,x1,z));previous=l.Y;
            }
        }
        g.DrawRectangle(null,SliceEdge,rect);
        g.DrawLine(SliceFocus,p.Project(tick,x0,z0),br);
        if(focus is not {} node||node.Tick!=tick)return;
        if(node.Width==0){
            var cross=p.Project(tick,node.AxisX,node.HeightZ);
            g.DrawLine(SliceFocus,p.Project(tick,node.AxisX,z0),p.Project(tick,node.AxisX,z1));
            g.DrawLine(SliceFocus,p.Project(tick,x0,node.HeightZ),p.Project(tick,x1,node.HeightZ));
            g.DrawEllipse(LineBright,null,cross,3,3);
            return;
        }
        double end=node.LaneX+node.Width,zHit=node.HeightZ;
        var left=p.Project(tick,node.LaneX,z1);var right=p.Project(tick,end,z0);
        g.DrawRectangle(SliceCell,null,new Rect(left,right));
        if(XAxis108!=null||Groups==32)
            g.DrawLine(SliceFocus,p.Project(tick,node.AxisX,z1),p.Project(tick,node.AxisX,z0));
        else{
            g.DrawLine(SliceFocus,left,p.Project(tick,node.LaneX,z0));
            g.DrawLine(SliceFocus,p.Project(tick,end,z1),right);
        }
        g.DrawLine(SliceFocus,p.Project(tick,x0,zHit),p.Project(tick,x1,zHit));
        g.DrawLine(SliceActive,p.Project(tick,node.LaneX,zHit),p.Project(tick,end,zHit));

    }
}
