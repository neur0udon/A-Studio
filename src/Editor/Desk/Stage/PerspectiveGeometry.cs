using Avalonia;
using M11;

namespace AStudio;

// Bounds and pointer positions use Avalonia DIPs. Y is the note's reference line,
// not the top of its glyph. The full lane interval includes the paint inset.
internal readonly record struct RoadBounds(double Left,double Right,double Y,double Top,double Bottom,double LaneWidth)
{
    internal double Width=>Right-Left;
    internal double MidX=>Left+Width*.5;
    internal Point Center=>new(MidX,Y);
    internal bool Contains(Point at)=>at.X>=Left&&at.X<Right&&at.Y>=Top&&at.Y<=Bottom;
}

internal readonly record struct RoadHit(int Index,Node Node,RoadBounds Bounds,int Edge,double Distance)
{
    internal bool Direct {get;init;}
    internal AirDiagonal? Ribbon {get;init;}
}

// Stateless geometry only. The editor owns document identity, permissions,
// selection, pointer capture and transaction boundaries.
internal static class PerspectiveGeometry
{
    static bool Valid(SightPlane p)=>double.IsFinite(p.Width)&&p.Width>=300&&
        double.IsFinite(p.Height)&&p.Height>=160&&p.Start is >=0 and <=DeskMotion.Limit&&
        double.IsFinite(p.Range)&&p.Range>0&&p.NearY>p.Horizon&&p.Across>0;
    static bool Inside(SightPlane p,Point at)=>
        at.X>=0&&at.X<p.Width&&at.Y>=0&&at.Y<p.Height;
    static double Level(Node n)=>n.Elevated?Math.Clamp((double)n.Height,0,20):0;
    static double Pitch(SightPlane p,double tick)=>p.Across*p.Scale(tick)/16;
    static double Y(SightPlane p,double tick,double height)=>p.Project(tick,8,height).Y;

    // Invert the same perspective for every height. Saturation here is for index
    // searches. Editing checks the actual start and *clipped* far row first.
    internal static double AtY(SightPlane p,double y,double height){
        if(y>=Y(p,p.Start,height))return p.Start;
        if(y<=Y(p,p.Far,height))return p.Far;
        double r=(p.NearY-y)/(p.NearY-p.Horizon);
        double unit=RoadCamera91.Invert(r,p.HeightStep*Math.Clamp(height,Math.Min(-20,p.SkyBottom91),Math.Max(20,p.SkyTop)));
        double t=p.AtDepth(unit);
        double half=Math.Round(t*2,MidpointRounding.AwayFromZero)*.5;
        if(half>=p.Start&&half<=p.Far&&Y(p,half,height)==y)return half;
        // Playback may leave a fractional origin. Restore an exact depth
        // relative to it only when that time projects to the identical DIP.
        double offset=p.Start+Math.Round((t-p.Start)*2,MidpointRounding.AwayFromZero)*.5;
        return offset<=p.Far&&Y(p,offset,height)==y?offset:t;
    }

    // Compare with the very same lane boundaries used for drawing.
    // [left,right) keeps touching notes disjoint, including on the horizon.
    internal static bool TryPoint(SightPlane p,Point at,double height,out double tick,out int lane){
        tick=0;lane=-1;
        if(!Valid(p)||!Inside(p,at)||!double.IsFinite(height)||
           at.Y>Y(p,p.Start,height)||at.Y<Y(p,p.Far,height))return false;
        double t=AtY(p,at.Y,height);
        if(at.X<p.Project(t,0).X||at.X>=p.Project(t,16).X)return false;
        int lo=0,hi=16;
        while(lo+1<hi){
            int mid=(lo+hi)/2;
            if(at.X<p.Project(t,mid).X)hi=mid;else lo=mid;
        }
        tick=t;lane=lo;return true;
    }

    static bool SnapTime(SightPlane p,BeatGrid grid,double y,double height,int divisions,double raw,out long tick){
        tick=0;
        if(divisions<0)return false;
        try{
            double half=grid.Midpoint(raw,divisions);
            if(half>=p.Start&&half<=p.Far&&Y(p,half,height)==y)raw=half;
            long snapped=grid.Snap(raw,divisions);
            if(snapped<p.Start||snapped>p.Far)return false;
            tick=snapped;return true;
        }catch(ChartEditException e)when(e.Code=="BOUNDS"){return false;}
    }
    internal static bool TrySnap(SightPlane p,BeatGrid grid,Point at,double height,int divisions,out ChartPoint point){
        point=default;
        if(!TryPoint(p,at,height,out double raw,out int lane)||
           !SnapTime(p,grid,at.Y,height,divisions,raw,out long tick))return false;
        point=new(tick,lane);return true;
    }

    // Match PreviewSurface.DrawNote. A ground record can carry Height=8.
    // Only Air, AirSlide and Crush are elevated, and CC draws a 6 DIP dot.
    internal static bool TryProject(SightPlane p,Node n,out RoadBounds box){
        box=default;
        if(!Valid(p)||!(n.Tick>=p.Start&&n.Tick<=p.Far)||
           !(n.Width>0&&n.Width<=16&&Math.Abs(n.X+n.Width*.5-8)+n.Width*.5<=Math.Max(8,p.SkySpan)+1e-6)||n.Elevated&&!float.IsFinite(n.Height))return false;
        double h=Level(n);
        Point a=p.Project(n.Tick,n.X,h),b=p.Project(n.Tick,n.X+n.Width,h);
        double left=a.X,right=b.X,y=a.Y,s=p.Scale(n.Tick);
        if(!(left<right))return false;
        double top,bottom;
        if(n.Role=="CC"){
            double center=left+(right-left)*.5;
            left=center-3;right=center+3;top=y-3;bottom=y+3;
        }else if(n.Elevated){
            if(n.Kind==Kind.Air){
                var rect=p.AirRect(left,y,right-left,s);
                top=rect.Top;bottom=rect.Bottom;
            }else{top=y-p.AirHeight(s);bottom=y;}
        }else{
            double half=p.GroundHeight(s)*.5;
            top=y-half;bottom=y+half;
        }
        if(bottom<0||top>=p.Height)return false;
        box=new(left,right,y,top,bottom,Pitch(p,n.Tick));
        return true;
    }

    // Layer skins use the full rectangular surface of the AIR key.
    // Neither its label nor the stalk down to the road is an edit target.
    static bool Candidate(SightPlane p,Node n,int index,Point at,out RoadHit hit){
        hit=default;
        if(!TryProject(p,n,out var b))return false;
        bool dot=n.Role=="CC";
        double distance=Math.Abs(at.Y-b.Y);
        if(!dot&&!n.Elevated)at=p.FacePoint91(at,b.Y,p.Scale(n.Tick),b.Bottom-b.Top);
        if(at.X<b.Left||at.X>=b.Right)return false;
        bool direct=at.Y>=b.Top&&at.Y<=b.Bottom;
        if(!direct&&(dot||distance>7))return false;
        double band=Math.Min(7,b.Width*.235);
        int edge=dot?0:at.X-b.Left<=band?-1:b.Right-at.X<=band?1:0;
        hit=new(index,n,b,edge,distance){Direct=direct};
        return true;
    }
    static int Compare(RoadHit a,RoadHit b){
        int c=b.Direct.CompareTo(a.Direct);
        if(c==0&&a.Direct)c=b.Node.Elevated.CompareTo(a.Node.Elevated);
        if(c==0)c=a.Distance.CompareTo(b.Distance);
        if(c==0)c=b.Node.Elevated.CompareTo(a.Node.Elevated);
        if(c==0)c=a.Node.Tick.CompareTo(b.Node.Tick);
        return c!=0?c:a.Index.CompareTo(b.Index);
    }

    // order is PerspectiveData.ByTime, a stable index into Chart.Physical.
    // Return all matches in deterministic order so a covered object remains
    // accessible by its own physical index. Never collapse by tick and lane.
    static RoadHit[] Find(Node[] rows,int[] order,SightPlane p,Point at,bool air,bool? elevated,PerspectiveData? data=null){
        if(!Valid(p)||!Inside(p,at)||order.Length==0||!air&&elevated==true)return [];
        int First(double tick){
            int lo=0,hi=order.Length;
            while(lo<hi){
                int mid=lo+(hi-lo)/2;
                if(rows[order[mid]].Tick<tick)lo=mid+1;else hi=mid;
            }
            return lo;
        }
        // Bound the search by the largest projected glyph, then test its precise skin.
        double high=air&&elevated!=false?20:0;
        int first=First(AtY(p,at.Y+p.SearchMargin,high)-1);
        int end=First(AtY(p,at.Y-p.SearchMargin,0)+1);
        List<RoadHit>? found=null;
        for(int j=first;j<end;j++){
            int index=order[j];
            var n=data==null?rows[index]:data.VisibleNodeR6(index);
            if(n.Elevated&&!air||elevated.HasValue&&n.Elevated!=elevated.Value)continue;
            if(data!=null&&AirDiagonal.Physical(p,data,n,index,out var diagonal)){
                if(n.Tick<p.Start||n.Tick>p.Far||!diagonal.Hit(at,out int edge,out double distance))continue;
                var rect=diagonal.Bounds;
                var b=new RoadBounds(rect.Left,rect.Right,p.Project(n.Tick,8,n.Height).Y,rect.Top,rect.Bottom,Pitch(p,n.Tick));
                (found??=[]).Add(new RoadHit(index,n,b,edge,distance){Direct=true,Ribbon=diagonal});
            }else if(Candidate(p,n,index,at,out var hit)){
                // An imported EX end with no AIR plate only paints a marker
                // when selected. Keep it in the pile without claiming a key.
                if(data!=null&&n.Kind==Kind.Slide&&n.Role=="EX"&&!(air&&data.Combo.NativeAirTail814(index)))
                    hit=hit with{Direct=false};
                (found??=[]).Add(hit);
            }
        }
        if(found==null)return [];
        found.Sort(Compare);
        return found.ToArray();
    }
    internal static RoadHit[] Hits(PerspectiveData data,SightPlane p,Point at,bool air,bool? elevated=null)=>
        data.Chart is {} chart?Find(chart.Physical,data.ByTime,p,at,air,elevated,data):[];

    static bool Grab(SightPlane p,RoadHit hit,Point down,Point at){
        var n=hit.Node;
        return Inside(p,down)&&Inside(p,at)&&n.Tick==Math.Truncate(n.Tick)&&
            n.Width>=1&&n.Width<=16&&n.Width==MathF.Truncate(n.Width)&&
            (hit.Ribbon is {} ribbon?ribbon.Hit(down,out var grip,out _)&&grip==hit.Edge:
             Candidate(p,n,hit.Index,down,out var current)&&current.Bounds==hit.Bounds&&current.Edge==hit.Edge);
    }
    // The storage anchor is integral, but the fixed side of a resized key
    // must stay at its original fractional position on the road.
    internal static (int X,int Width) ResizeAnchorR6(double left,int width,int edge,int dx){
        int anchor=(int)Math.Floor(left);
        int right=anchor+width;
        if(edge<0)anchor=Math.Clamp(anchor+dx,0,right-1);
        else right=Math.Clamp(right+dx,anchor+1,anchor+(int)Math.Floor(16-left));
        return (anchor,right-anchor);
    }
    // Width is a delta in lanes at the original depth. Vertical motion has no
    // effect. Allow the exact outer right edge only for an existing resize.
    internal static bool TryResize(SightPlane p,RoadHit hit,Point down,Point at,out int x,out int width){
        x=width=0;
        if(hit.Edge==0||!Grab(p,hit,down,at))return false;
        var n=hit.Node;
        if(at.X<p.Project(n.Tick,0).X||at.X>p.Project(n.Tick,16).X)return false;
        double displacement=(at.X-down.X)/hit.Bounds.LaneWidth;
        double half=Math.Floor(displacement)+.5;
        if(down.X+half*hit.Bounds.LaneWidth==at.X)displacement=half;
        int dx=(int)Math.Round(displacement,MidpointRounding.AwayFromZero);
        (x,width)=ResizeAnchorR6(n.X,(int)n.Width,hit.Edge,dx);
        return true;
    }
    // Retain the vertical grab offset in DIPs and the horizontal offset in
    // lane units. Recompute pitch at the pointer depth, not at the judge line.
    internal static bool TryMove(SightPlane p,BeatGrid grid,RoadHit hit,Point down,Point at,int divisions,
        out ChartPoint target){
        target=default;
        if(divisions<0||!Grab(p,hit,down,at))return false;
        var n=hit.Node;
        long tick=(long)n.Tick;
        double raw=n.Tick,level=Level(n);
        if(Math.Abs(at.Y-down.Y)>=2){
            var anchor=new Point(at.X,at.Y-(down.Y-hit.Bounds.Y));
            if(!TryPoint(p,anchor,level,out raw,out _)){
                // The held point can be several pixels away from the timing
                // centre. Re-entering the visible lane is a valid drag too.
                if(!TryPoint(p,at,level,out _,out _))return false;
                raw=AtY(p,anchor.Y,level);
            }
            if(!SnapTime(p,grid,anchor.Y,level,divisions,raw,out tick))return false;
        }else if(at.X<p.Project(raw,0).X||at.X>=p.Project(raw,16).X)return false;
        double center=p.Width*.5;
        double dx=(at.X-center)/Pitch(p,raw)-(down.X-center)/hit.Bounds.LaneWidth;
        int x=(int)MathF.Floor(n.X)+(int)Math.Round(dx,MidpointRounding.AwayFromZero);
        // Clamp the full key, not the pointer's offset from the grabbed
        // edge. A key six lanes wide remains movable in both outer lanes.
        target=new(tick,Math.Clamp(x,0,16-(int)n.Width));return true;
    }

    // No window, file, clock or input service. The production projection and
    // interaction paths above are exercised with synthetic physical records.
    internal static object SelfTest(){
        int checks=0,roundTrips=0;
        void Check(bool ok,string name){
            if(!ok)throw new InvalidDataException("PerspectiveGeometry "+name);
            checks++;
        }
        SightPlane[] planes=[
            new(300,160,0,120),new(900,565,123.375,15360),new(1120,740,24000,3840),
            new(1920,1080,DeskMotion.Limit-321.25,3840),new(2560,1440,0,3840)];
        foreach(var p in planes){
            double mid=Math.Floor(p.Start+(p.Far-p.Start)/2)+.5;
            foreach(double height in new[]{0d,8,20,27,-3}){
                double near=Y(p,p.Start,height),far=Y(p,p.Far,height);
                Check(near>far,"fall towards judge");
                Check(!TryPoint(p,new(p.Width/2,Math.BitIncrement(near)),height,out _,out _)&&
                      !TryPoint(p,new(p.Width/2,Math.BitDecrement(far)),height,out _,out _),"clipped depth");
                foreach(double t in new[]{p.Start,Math.Ceiling(p.Start),mid,Math.Floor(p.Far),p.Far}){
                    for(int k=0;k<=16;k++){
                        Point q=p.Project(t,k,height);
                        if(q.Y<0){
                            Check(!TryPoint(p,q,height,out _,out _),"above control");continue;
                        }
                        bool got=TryPoint(p,q,height,out double raw,out int lane);
                        Check(k==16?!got:got&&lane==k&&raw==t,$"lane {k} tick {t} height {height}");
                        bool before=TryPoint(p,new(Math.BitDecrement(q.X),q.Y),height,out _,out lane);
                        Check(k==0?!before:before&&lane==k-1,"open right boundary");
                        if(k==16)continue;
                        var center=p.Project(t,k+.5,height);
                        Check(TryPoint(p,center,height,out raw,out lane)&&lane==k&&raw==t,"lane centre");
                        roundTrips++;
                    }
                }
            }
        }

        var road=new SightPlane(1120,740,0,3840);
        var grid=new BeatGrid(new M11.Timing([new(0,4,4)],[]));
        var sky=road.Project(road.Far,8.5,20);
        Check(sky.Y<road.Horizon&&TryPoint(road,sky,20,out var skyTick,out var skyLane)&&
            skyTick==road.Far&&skyLane==8&&!TryPoint(road,sky,0,out _,out _),"AIR above horizon");
        var end=planes[3];
        Check(!TryPoint(end,new(end.Width/2,end.Horizon),0,out _,out _),"empty road beyond tick limit");
        Check(!TryPoint(road,new(double.NaN,0),0,out _,out _)&&
            !TryPoint(road,sky,double.NaN,out _,out _)&&
            !TryPoint(road with{Range=0},sky,0,out _,out _)&&
            !TryPoint(road with{Width=299},sky,0,out _,out _),"invalid plane");
        Check(TrySnap(road,grid,road.Project(400d/3,3.5,8),8,9,out var placed)&&
            placed==new ChartPoint(160,3),"ninth midpoint");
        var clipped=new SightPlane(900,565,100.25,120);
        Check(!TrySnap(clipped,grid,clipped.Project(101,4),0,1,out _)&&
              !TrySnap(clipped,grid,clipped.Project(220,4),0,2,out _)&&
              !TrySnap(end,grid,end.Project(end.Far,4),0,2,out _),"offscreen snaps");

        static Node Key(Kind kind,double tick,float x,float width,float high=8,string role="N")=>
            new(kind,tick,x,width,high,0,role);
        static RoadHit[] Pick(SightPlane p,Node[] rows,Point at,bool air=true,bool? elevated=null)=>
            Find(rows,Enumerable.Range(0,rows.Length).OrderBy(i=>rows[i].Tick).ToArray(),p,at,air,elevated);
        Node[] stack=[Key(Kind.Tap,960,4,4),Key(Kind.Air,960,4,4,0),
            Key(Kind.Damage,960,4,4),Key(Kind.Crush,960,4,4,0),Key(Kind.Tap,960,8,1)];
        var ground=road.Project(960,6);
        var all=Pick(road,stack,ground).Select(h=>h.Index).ToArray();
        Check(all.SequenceEqual(new[]{1,3,0,2})&&
            Pick(road,stack,ground,false).Select(h=>h.Index).SequenceEqual(new[]{0,2})&&
            Pick(road,stack,ground,true,true).Select(h=>h.Index).SequenceEqual(new[]{1,3})&&
            Pick(road,stack,ground,false,true).Length==0,"stack and filter");
        Check(Pick(road,stack,road.Project(960,8)).Single().Index==4,"shared side");
        var flying=Key(Kind.Air,960,4,4);
        var high=road.Project(960,6,8);
        Check(Pick(road,[flying],ground).Length==0&&Pick(road,[flying],high).Single().Node==flying&&
            Pick(road,[flying],high,false).Length==0,"foot and glyph");
        var dot=Key(Kind.AirSlide,960,4,4,8,"CC");
        Check(Pick(road,[dot],high).Single().Edge==0&&
            Pick(road,[dot],new(high.X+4,high.Y)).Length==0,"CC footprint");
        Check(!TryProject(road,Key(Kind.Tap,-1,0,1),out _)&&
            !TryProject(road,Key(Kind.Tap,road.Far+1,0,1),out _)&&
            !TryProject(road,Key(Kind.Tap,0,15,2),out _)&&
            !TryProject(road,Key(Kind.Air,0,0,1,float.NaN),out _),"invalid or hidden notes");

        var shifted=Key(Kind.Tap,1001,5.25f,3);
        Check(TryProject(road,shifted,out var offset)&&
            Pick(road,[shifted],road.Project(1001,5.125)).Length==0&&
            Pick(road,[shifted],road.Project(1001,8.125)).Length==1,"fractional footprint");
        var shiftedHit=Pick(road,[shifted],offset.Center).Single();
        Check(TryMove(road,grid,shiftedHit,offset.Center,new Point(offset.MidX+offset.LaneWidth,offset.Y),4,
            out var shiftedAnchor)&&shiftedAnchor==new ChartPoint(1001,6),"fractional move anchor");
        Check(ResizeAnchorR6(5.25,3,-1,-32)==(0,8)&&ResizeAnchorR6(5.25,3,1,32)==(5,10)&&
            ResizeAnchorR6(5,3,1,32)==(5,11),"fractional resize keeps fixed side");

        foreach(var n in new[]{Key(Kind.ExTap,1001,5,3),Key(Kind.Air,1001,5,3)}){
            Check(TryProject(road,n,out var b),"project note");
            var midHit=Pick(road,[n],b.Center).Single();
            Check(midHit.Edge==0&&b.Y==road.Project(1001,6.5,Level(n)).Y,"body");
            var translated=new Point(b.MidX+b.LaneWidth,b.Y+1.5);
            Check(TryMove(road,grid,midHit,b.Center,translated,4,out var moved)&&
                moved==new ChartPoint(1001,6),"horizontal move preserves off-grid tick");
            var destination=road.Project(1440,8.5,Level(n));
            Check(TryMove(road,grid,midHit,b.Center,destination,4,out moved)&&
                moved==new ChartPoint(1440,7),"movement with depth");
            foreach(int side in new[]{-1,1}){
                var down=new Point(side<0?b.Left+3:b.Right-3,b.Y);
                var hit=Pick(road,[n],down).Single();
                Check(hit.Edge==side,"edge grip");
                var up=new Point(down.X+side*2*b.LaneWidth,down.Y-15);
                Check(TryResize(road,hit,down,up,out int x,out int width)&&
                    width==5&&x==(side<0?3:5),"fixed opposite side");
                var cross=new Point(down.X-side*4*b.LaneWidth,down.Y);
                Check(TryResize(road,hit,down,cross,out x,out width)&&
                    width==1&&x==(side<0?7:5),"minimum width");
                Check(!TryResize(road with{Start=1},hit,down,up,out _,out _),"changed view");
            }
        }
        return new{verdict="PASS",checks,roundTrips,planes=planes.Length,stack=all,gui=false,audio=false};
    }
}
