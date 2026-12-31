using System.Runtime.CompilerServices;

namespace AStudio;

internal readonly record struct CanvasPixel(double X,double Y);
internal readonly record struct GridMark(long Tick,long Bar,int Beat,int Part,int Top,int Bottom)
{
    internal bool IsBar=>Beat==0 && Part==0;
    internal bool IsBeat=>Part==0;
}

// Meter positions are read from the sealed timing model. Bar, beat and part
// are zero-based. A mark is always calculated from its segment origin.
internal sealed class BeatGrid
{
    readonly ImmutableArray<M11.Signature> signatures;
    readonly MeterOrigins exact;
    readonly Func<double,int,long> snap;
    internal Guid DocumentId {get;}
    internal BeatGrid(Document d){DocumentId=d.View.Key.Document;exact=d.ExactMeters;signatures=exact.Marks;snap=d.Snap;}
    // Meter fixtures use the exact same rounding as Document.
    internal BeatGrid(M11.Timing timing){
        signatures=[..timing.Measures];
        if(signatures.IsEmpty||signatures[0].Bar!=0)throw Bounds();
        for(int i=0;i<signatures.Length;i++){
            var m=signatures[i];
            if(m.Top is <1 or >4096||m.Bottom is <1 or >64||!double.IsFinite(m.Tick)||
                i>0&&(m.Bar<=signatures[i-1].Bar||m.Tick<=signatures[i-1].Tick))throw Bounds();
        }
        exact=MeterOrigins.For(timing);signatures=exact.Marks;
        snap=(t,n)=>GridDensity.Snap(timing,t,n);
    }
    static ChartEditException Bounds()=>new("BOUNDS","网格或时间超出范围");
    internal long Snap(double tick,int divisions){
        if(!double.IsFinite(tick)||tick is <0 or >1_000_000_000 || divisions<0)throw Bounds();
        long result=snap(tick,divisions);
        return result is >=0 and <=1_000_000_000 ? result : throw Bounds();
    }

    // A window can begin millions of bars into the chart. Seek the segment
    // containing the first visible rounded tick, including fractional origins.
    int SegmentAt(double tick){
        int lo=0,hi=signatures.Length;
        while(lo+1<hi){
            int mid=lo+(hi-lo)/2;
            if(signatures[mid].Tick<=tick)lo=mid;else hi=mid;
        }
        return lo;
    }
    // Compute a candidate half interval with a single division. Adding an
    // already-rounded interval to the meter origin can change the lowest bit.
    internal double Midpoint(double tick,int divisions){
        if(!double.IsFinite(tick)||tick is <0 or >1_000_000_000||divisions<0)throw Bounds();
        return exact.Half(tick,divisions);
    }
    internal IEnumerable<GridMark> Lines(double from,double to,double logicalHeight,int divisions){
        if(!double.IsFinite(from)||!double.IsFinite(to)||from<0||to<=from||to>1_000_000_000||
            !double.IsFinite(logicalHeight)||logicalHeight<=0||divisions<0)throw Bounds();
        if(logicalHeight/(to-from)<2||divisions<31){
            foreach(var mark in RegularLines(from,to,logicalHeight,divisions))yield return mark;
            yield break;
        }
        using var line=RegularLines(from,to,logicalHeight,divisions).GetEnumerator();
        bool any=line.MoveNext();
        int segment=SegmentAt(from);
        for(long t=(long)Math.Ceiling(from);t<=to;t++){
            while(segment+1<signatures.Length&&signatures[segment+1].Tick<=t)segment++;
            if(any&&line.Current.Tick==t){
                yield return line.Current;
                any=line.MoveNext();
            }else if(GridDensity.Fine(signatures[segment].Bottom,divisions)){
                var m=signatures[segment];
                long total=(long)Math.Floor((t-m.Tick)/m.Beat);
                yield return new GridMark(t,m.Bar+total/m.Top,(int)(total%m.Top),1,m.Top,m.Bottom);
            }
        }
    }
    IEnumerable<GridMark> RegularLines(double from,double to,double logicalHeight,int divisions){
        double scale=logicalHeight/(to-from),next=from;
        for(int i=SegmentAt(from-.5);i<signatures.Length && next<=to;i++){
            // A meter change on every bar must not defeat per-segment decimation.
            // Only thin line rendering. Every meter remains available to Snap.
            double start=next;
            if(i+1<signatures.Length&&signatures[i+1].Tick<=start-.5)i=SegmentAt(start-.5);
            var m=signatures[i];
            if(m.Tick>to+.5)yield break;

            // Decimate only drawing. Pointer quantisation always uses the requested divisions.
            // A subdivision smaller than one integer tick cannot be rendered unambiguously.
            int parts=divisions>1 && m.Beat/divisions>=1 && m.Beat*scale/divisions>=2 ? divisions : 1;
            long stride=1;
            if(parts==1 && m.Beat*scale<4){
                var skip=Math.Ceiling(2/(m.Length*scale));
                stride=m.Top*(long)Math.Clamp(skip,1,1_000_000_001);
            }
            long denominator=(long)m.Bottom*parts;
            long k0=Math.Max(0,(long)Math.Floor((start-.5-m.Tick)*denominator/1920));
            long first=k0-k0%stride;
            long perBar=(long)m.Top*parts;
            for(long k=first;;k+=stride){
                // Segment boundaries are owned by the new signature, including a fractional tick.
                long bars=k/perBar;
                if(i+1<signatures.Length && bars>=signatures[i+1].Bar-m.Bar)break;
                long tick=exact.Start[i].Mark(k,denominator);
                if(tick>to)break;
                if(tick<start)continue;
                yield return new GridMark(tick,m.Bar+bars,(int)(k/parts%m.Top),(int)(k%parts),m.Top,m.Bottom);
                // Two exact positions can round toward one another by one tick.
                next=tick+Math.Max(0,2/scale-1);
            }
        }
    }
}

// Immutable orthographic viewport. Dimensions and pointer coordinates use
// physical pixels. Margins match the desktop's 88/105/34/62 logical units.
// A changed DPI creates a new frame without changing the visible tick range.
internal sealed class Viewport
{
    const double Limit=1_000_000_000;
    readonly BeatGrid grid;
    internal double Width {get;}
    internal double Height {get;}
    internal double DpiScale {get;}
    internal double Origin {get;}
    internal double Range {get;}
    internal double Far=>Origin+Range;
    internal double Left=>88*DpiScale;
    internal double Right=>Width-105*DpiScale;
    internal double Top=>34*DpiScale;
    internal double Bottom=>Height-62*DpiScale;
    internal double LaneWidth=>(Right-Left)/16;
    internal Viewport(Document doc,double width,double height,double dpiScale,double origin,double range)
        :this(new BeatGrid(doc),width,height,dpiScale,origin,range){}
    Viewport(BeatGrid model,double width,double height,double dpiScale,double origin,double range){
        grid=model;Width=width;Height=height;DpiScale=dpiScale;Origin=origin;Range=range;
        if(!double.IsFinite(width)||!double.IsFinite(height)||!double.IsFinite(dpiScale)||dpiScale<=0||
            LaneWidth<1||Bottom-Top<1||!double.IsFinite((Bottom-Top)/dpiScale)||
            !double.IsFinite(range)||!double.IsFinite(origin)||
            origin<0||range<1||Far>Limit)throw Bounds();
    }
    static ChartEditException Bounds()=>new("BOUNDS","画布、轨道或刻度越界");
    internal bool Matches(RevisionKey key)=>grid.DocumentId==key.Document;
    internal bool Contains(CanvasPixel p)=>p.X>=Left&&p.X<Right&&p.Y>=Top&&p.Y<=Bottom;
    internal double X(double boundary){
        if(!double.IsFinite(boundary)||boundary<0||boundary>16)throw Bounds();
        return boundary==16?Right:Left+boundary*LaneWidth;
    }
    internal double Y(double tick){
        if(!double.IsFinite(tick)||tick<Origin||tick>Far)throw Bounds();
        return tick-Origin<=Far-tick
            ? Bottom-(tick-Origin)/Range*(Bottom-Top)
            : Top+(Far-tick)/Range*(Bottom-Top);
    }
    internal double Tick(double y){
        if(!double.IsFinite(y)||y<Top||y>Bottom)throw Bounds();
        double raw=Bottom-y<=y-Top
            ? Origin+(Bottom-y)/(Bottom-Top)*Range
            : Far-(y-Top)/(Bottom-Top)*Range;
        // Avoid moving a grid midpoint to the previous step on inverse projection.
        // Only canonicalise if it paints the exact same physical coordinate.
        double half=Math.Round(raw*2,MidpointRounding.AwayFromZero)*.5;
        return raw!=half&&half>=Origin&&half<=Far&&Y(half)==y?half:raw;
    }
    // A fraction such as 240/7 can land just below its own grid midpoint
    // after a pixel round trip. Restore the original point only when it
    // projects to exactly the same coordinate. M11 still decides rounding.
    internal double Tick(double y,int divisions,double grabOffset=0){
        double raw=Tick(y)+grabOffset;
        double midpoint=grid.Midpoint(raw,divisions);
        double pointer=midpoint-grabOffset;
        return midpoint<=Limit&&pointer>=Origin&&pointer<=Far&&Y(pointer)==y?midpoint:raw;
    }
    internal int Lane(double x){
        if(!(x>=Left && x<Right))throw Bounds();
        // Compare to the same calculated boundaries used for drawing. This avoids
        // off-by-one hits at a fractional-DPI edge without widening a lane.
        int lo=0,hi=16;
        while(lo+1<hi){int mid=(lo+hi)/2;if(x<X(mid))hi=mid;else lo=mid;}
        return lo;
    }
    internal CanvasPixel Project(ChartPoint point){
        if(point.Lane is <0 or >15)throw Bounds();
        return new(X(point.Lane+.5),Y(point.Tick));
    }
    internal ChartPoint Point(CanvasPixel pixel,int divisions=0)
        =>new(grid.Snap(Tick(pixel.Y,divisions),divisions),Lane(pixel.X));
    // Immutable frames may be shared by several zoom levels. The cache is weak
    // and keyed by frame identity, so edits never reuse an old physical mapping.
    sealed class TimeIndex
    {
        readonly Item[] ordered;
        internal TimeIndex(Frame frame){
            ordered=frame.Items.ToArray();
            Array.Sort(ordered,static (a,b)=>a.Tick==b.Tick?a.Index.CompareTo(b.Index):a.Tick.CompareTo(b.Tick));
        }
        int First(long tick){
            int lo=0,hi=ordered.Length;
            while(lo<hi){
                int mid=lo+(hi-lo)/2;
                if(ordered[mid].Tick<tick)lo=mid+1;else hi=mid;
            }
            return lo;
        }
        internal ReadOnlySpan<Item> Window(double from,double to){
            int first=First((long)Math.Ceiling(from)),end=First((long)Math.Floor(to)+1);
            return ordered.AsSpan(first,end-first);
        }
    }
    static readonly ConditionalWeakTable<Frame,TimeIndex> indices=new();
    TimeIndex ByTime(Frame frame){
        if(!Matches(frame.Key))throw new ChartEditException("STALE","画布与谱面不属于同一文档");
        return indices.GetValue(frame,static f=>new TimeIndex(f));
    }
    internal ReadOnlySpan<Item> Visible(Frame frame)=>ByTime(frame).Window(Origin,Far);
    internal ReadOnlySpan<Item> RecordsAt(Frame frame,long tick){
        if(tick is <0 or >1_000_000_000)throw Bounds();
        return ByTime(frame).Window(tick,tick);
    }
    internal ChartPoint Hit(Frame frame,CanvasPixel pixel,double tolerance=7)=>HitTest(frame,pixel,tolerance,false);
    internal ChartPoint InspectStack(Frame frame,CanvasPixel pixel)=>HitTest(frame,pixel,7,true);
    internal ChartPoint GesturePoint(Frame frame,CanvasPixel pixel,double tolerance)=>
        HitTest(frame,pixel,tolerance,true);
    ChartPoint HitTest(Frame frame,CanvasPixel pixel,double tolerance,bool stack){
        var index=ByTime(frame);
        if(!Contains(pixel)||!double.IsFinite(tolerance)||tolerance<0)throw Bounds();
        int lane=Lane(pixel.X);
        double padding=Math.Min(tolerance*DpiScale,Bottom-Top);
        // Widen the candidate interval by one tick for floating point roundoff.
        // The final inclusion test is in pixels, without an expanded hit area.
        double from=Math.Max(Origin,Tick(Math.Min(Bottom,pixel.Y+padding))-1);
        double to=Math.Min(Far,Tick(Math.Max(Top,pixel.Y-padding))+1);
        double nearest=double.PositiveInfinity,second=double.PositiveInfinity;
        long found=-1;
        foreach(var n in index.Window(from,to)){
            if(n.X>lane||lane>=n.X+n.Width)continue;
            if(stack&&n.Tick==found)continue;
            double y=Y(n.Tick);
            if(pixel.Y<y-padding||pixel.Y>y+padding)continue;
            double distance=Math.Abs(y-pixel.Y);
            if(distance<nearest){second=nearest;nearest=distance;found=n.Tick;}
            else if(distance<second)second=distance;
        }
        if(found<0)throw new ChartEditException("MISS","点击位置没有物理记录");
        // A whole tick can be less than 1e-8 px on an overview.
        if(second-nearest<Math.Min(1e-8,(Bottom-Top)/Range*.25))
            throw new ChartEditException("AMBIGUOUS","命中距离相同，请按物理序号选择");
        return new(found,lane);
    }
    internal IEnumerable<GridMark> Lines(int divisions)=>grid.Lines(Origin,Far,(Bottom-Top)/DpiScale,divisions);
    internal Viewport AtOrigin(double origin)=>new(grid,Width,Height,DpiScale,origin,Range);
    internal Viewport Resize(double width,double height,double dpiScale)=>new(grid,width,height,dpiScale,Origin,Range);
    internal Viewport Scroll(double ticks){
        if(!double.IsFinite(ticks))throw Bounds();
        return new(grid,Width,Height,DpiScale,Math.Clamp(Origin+ticks,0,Limit-Range),Range);
    }
    internal Viewport Zoom(double factor,double anchorY){
        if(!double.IsFinite(factor)||factor<=0)throw Bounds();
        double anchor=Tick(anchorY);
        double next=Math.Clamp(Range/factor,1,Limit);
        double origin=Math.Clamp(anchor-(Bottom-anchorY)/(Bottom-Top)*next,0,Limit-next);
        return new(grid,Width,Height,DpiScale,origin,next);
    }
}
