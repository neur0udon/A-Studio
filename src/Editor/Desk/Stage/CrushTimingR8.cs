using Avalonia;
using Avalonia.Media;
using M11;

namespace AStudio;

// One clock per Crush, including across LC, ST and same-tick corners.
// A zero interval has geometry only. The signed maximum means head only.
internal readonly record struct CrushRunR8(long First,long Last,uint Interval) {
    internal long End=>Interval>=int.MaxValue?First:Last;
    internal long AtOrAfter(double time,bool include){
        if(Interval==0||time>End||Last<First)return long.MaxValue;
        if(time<First||time==First&&include)return First;
        long target=(long)(include?Math.Ceiling(time):Math.Floor(time)+1);
        long hit=First+(target-First+Interval-1)/Interval*Interval;
        return hit<=End?hit:long.MaxValue;
    }

    // Keep both visible ends when the spacing is subpixel. This limits only
    // the number of painted glyphs, never the underlying hits or their phase.
    internal IEnumerable<long> Visible(double from,double to,bool playing,int budget){
        long first=AtOrAfter(from,!playing);
        if(first==long.MaxValue||first>to||budget<=0)yield break;
        long span=((long)Math.Min(to,End)-first)/Interval;
        int count=(int)Math.Min(span+1,budget);
        if(count==1){yield return first;yield break;}
        for(int i=count-1;i>=0;i--)yield return first+(span*i/(count-1))*Interval;
    }
}

internal readonly record struct CrushVoiceR8(CrushRunR8 Clock,int Voices);
internal readonly record struct CrushSpanR8(CrushRunR8 Clock,int Tint);

internal sealed partial class PreviewSurface {
    int crushRemainingR8=CrushFrame815;
    int CrushBudgetR8=>Math.Min(crushShare815,crushRemainingR8);
    static void PaintCrushHandleR8(DrawingContext g,Point center,bool picked){
        g.DrawEllipse(Panel,CrushTrace,center,2.6,2.6);
        if(picked)g.DrawEllipse(null,Outline,center,5,5);
    }
    internal int CrushFaces815 {get;private set;}
    internal long FirstCrush815 {get;private set;}
    void PaintCrushHitR8(DrawingContext g,Rect slot,bool picked,long tick,ref Rect? previous){
        crushRemainingR8--;
        FirstCrush815=Math.Min(FirstCrush815,tick);
        // A straight frozen rail can stack hundreds of equal footprints.
        // Only skip an immediately repeated unselected face on this rail.
        if(!picked&&previous==slot)return;
        previous=picked?null:slot;
        CrushFaces815++;
        PaintCrush(g,slot.Deflate(Math.Min(1.5,Math.Min(slot.Width*.06,slot.Height*.08))));
        if(picked)g.DrawRectangle(null,Outline,slot.Inflate(1.1),2,2);
    }
    int PaintNativeCrushR8(DrawingContext g,SightPlane p,SpanNote span,CrushRunR8 run){
        if(run.Interval==0||CrushBudgetR8<=0)return 0;
        // The outgoing segment owns an exact corner. This also collapses
        // multiple same-tick bends onto the final X/Z without double hits.
        double from=Math.Max(p.PaintStart,span.Start.Tick);
        double end=span.End.Role is "EN" or "EX"?span.End.Tick:Math.BitDecrement(span.End.Tick);
        double to=Math.Min(end,p.Far);
        bool exclude=p.Passed(from);
        if(from>to||run.AtOrAfter(from,!exclude)>to)return 0;

        // Match the visible Bezier polyline. Native control ticks need not
        // be uniformly spaced, so elapsed time is not its curve parameter.
        int parts=RibbonParts(p,span),cursor=parts,hits=0;
        Span<PathPoint> points=stackalloc PathPoint[parts+1];
        points[0]=PathPoint.Of(span.Start);
        for(int i=1;i<=parts;i++)points[i]=PathPoint.Sample(span,i/(double)parts);
        Rect? previous=null;
        foreach(long tick in run.Visible(from,to,exclude,CrushBudgetR8)){
            while(cursor>1&&points[cursor-1].Tick>tick)cursor--;
            var a=points[cursor-1];var b=points[cursor];
            var n=b.Tick==a.Tick?b:PathPoint.Mix(a,b,Math.Clamp((tick-a.Tick)/(b.Tick-a.Tick),0,1));
            var left=p.Project(tick,n.X,n.Height);
            double width=Math.Max(1,p.Project(tick,n.X+n.Width,n.Height).X-left.X);
            double h=p.AirHeight(p.Scale(tick));
            PaintCrushHitR8(g,new Rect(left.X,left.Y-h,width,h),false,tick,ref previous);
            hits++;
        }
        return hits;
    }
}

internal sealed partial class PerspectiveData {
    internal readonly Dictionary<SpanNote,CrushSpanR8> CrushSpansR8=new(ReferenceEqualityComparer.Instance);
    internal readonly HashSet<int> CrushRowsR8=[];
    readonly List<CrushRunR8> nativeCrushR8=[];
    internal CrushVoiceR8[] CrushVoicesR8 {get;private set;}=[];

    void ReadCrushR8(Chart chart){
        // The preview parser has already paired every native segment with
        // its controls. Reuse those exact pairs for sampling and scoring.
        var rows=new Dictionary<Node,int>();
        void Add(Node n)=>rows[n]=rows.GetValueOrDefault(n)+1;
        foreach(var chain in ComboIndex.Chains(chart,true)){
            var a=chain[0].Start;
            if(a.Extra is not uint interval)continue;
            var run=new CrushRunR8((long)a.Tick,(long)chain[^1].End.Tick,interval);
            nativeCrushR8.Add(run);
            Add(a);
            foreach(var span in chain){
                CrushSpansR8[span]=new(run,a.Tint);
                Add(span.End);
                foreach(var control in span.Controls)Add(control);
            }
        }
        for(int i=0;i<chart.Physical.Length&&rows.Count!=0;i++){
            var n=chart.Physical[i];
            if(!rows.TryGetValue(n,out int remaining))continue;
            CrushRowsR8.Add(i);
            if(remaining==1)rows.Remove(n);else rows[n]=remaining-1;
        }
        // Flat playback builds a native-only view without calling Attach.
        if(nativeCrushR8.Count!=0)PlanCrushR8();
    }

    void PlanCrushR8(){
        var runs=nativeCrushR8.Concat(Paths.Where(v=>v.Pen=="crush"&&v.CrushInterval.HasValue)
            .Select(v=>new CrushRunR8(v.First,v.Last,v.CrushInterval!.Value)));
        CrushVoicesR8=runs.Where(r=>r.Interval>0).GroupBy(r=>r)
            .Select(g=>new CrushVoiceR8(g.Key,g.Count())).ToArray();
        BuildCycles815();
    }
}
