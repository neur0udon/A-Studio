using Avalonia;

namespace AStudio;

// A pointer on the ground and a point on the Z8 plane can have identical
// screen coordinates and very different timestamps. Give visible key rows
// priority for an arrow. Never borrow a note's X or width without Ctrl.
internal sealed partial class PerspectiveData {
    readonly record struct GroundRow110(long Tick,double Left,double Right,ushort Occupied,
        List<(double Left,double Right)>? Partial);
    GroundRow110[]? groundRows110;

    GroundRow110[] GroundRows110(){
        var map=new Dictionary<long,GroundRow110>();
        void Add(long tick,double x,int width){
            if(!double.IsFinite(x)||x<0||width is <1 or >16||x>16-width)return;
            bool exists=map.TryGetValue(tick,out var prev);
            int bits=prev.Occupied;
            var fractional=prev.Partial;
            if(x==Math.Truncate(x))bits|=((1<<width)-1)<<(int)x;
            else (fractional??=[]).Add((x,x+width));
            map[tick]=new(tick,exists?Math.Min(prev.Left,x):x,exists?Math.Max(prev.Right,x+width):x+width,
                (ushort)bits,fractional);
        }
        if(Chart is {} chart)for(int index=0;index<chart.Physical.Length;index++){
            var n=chart.Physical[index];
            if(n.Elevated||n.Role=="CC"||n.Tick!=(long)n.Tick||n.Width!=(int)n.Width)continue;
            Add((long)n.Tick,LaneXR6(index),(int)n.Width);
        }
        foreach(var path in Paths)
            if(path.Pen is "tap" or "hold" or "slide")
                foreach(var n in path.Nodes)Add(n.Tick,n.LaneX,n.Width);
        return map.Values.OrderBy(n=>n.Tick).ToArray();
    }

    internal bool GroundRowAt110(SightPlane p,Point at,out ChartPoint point){
        point=default;
        if(!double.IsFinite(at.X+at.Y)||at.X<0||at.X>=p.Width||at.Y<0||at.Y>=p.Height)return false;
        var rows=groundRows110??=GroundRows110();
        double radius=p.GroundHeight(1)*.55+1;
        double from=PerspectiveGeometry.AtY(p,at.Y+radius,0);
        double to=PerspectiveGeometry.AtY(p,at.Y-radius,0);
        int lo=0,hi=rows.Length;
        while(lo<hi){
            int ix=lo+((hi-lo)>>1);
            if(rows[ix].Tick<from)lo=ix+1;else hi=ix;
        }
        double best=double.PositiveInfinity;
        bool direct=false;
        for(int i=lo;i<rows.Length&&rows[i].Tick<=to;i++){
            var row=rows[i];long t=row.Tick;
            if(t<p.Start||t>p.Far)continue;
            var start=p.Project(t,row.Left);
            double dy=Math.Abs(start.Y-at.Y);
            double scale=p.Scale(t),height=p.GroundHeight(scale);
            Point tip=p.FacePoint91(at,start.Y,scale,height);
            if(Math.Abs(tip.Y-start.Y)>height*.5||tip.X<start.X||tip.X>=p.Project(t,row.Right).X)continue;
            // Use the row depth for X as well. At a key boundary, the
            // painted [left,right) interval decides which lane wins.
            int lane=(int)Math.Floor(row.Left),upper=(int)Math.Ceiling(row.Right);
            while(lane+1<upper){
                int mid=(lane+upper)>>1;
                if(tip.X<p.Project(t,mid).X)upper=mid;else lane=mid;
            }
            bool inside=(row.Occupied&(1<<lane))!=0;
            if(!inside&&row.Partial is {} spans)
                foreach(var span in spans)
                    if(tip.X>=p.Project(t,span.Left).X&&tip.X<p.Project(t,span.Right).X){inside=true;break;}
            if(direct&&!inside||direct==inside&&dy>=best)continue;
            best=dy;direct=inside;point=new(t,lane);
        }
        return double.IsFinite(best);
    }
}

internal sealed partial class DesktopWindow {
    bool SnapBrush110(SightPlane p,PerspectiveData data,Point at,string pen,double z,out ChartPoint point){
        return FloorSnapR2(p,data,at,pen is "air" or "down",out point);
    }
}
