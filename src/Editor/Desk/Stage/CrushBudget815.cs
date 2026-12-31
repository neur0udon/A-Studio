using M11;

namespace AStudio;

// A native clock has one renderable interval per span. Hand-drawn curves own
// a single interval even if they have many knots. Contacts and faces must use
// the same owner at bends and at the head-only sentinel.
internal readonly record struct Cycle815(CrushRunR8 Run,double From,double To,InkPath? Ink,SpanNote? Native);

internal sealed partial class PerspectiveData
{
    internal readonly TimelineIndex815<Cycle815> CycleTimes815=new(static v=>v.From,static v=>v.To);
    internal int CycleCount815 {get;private set;}
    void BuildCycles815(){
        if(CrushVoicesR8.Length==0){
            CycleTimes815.Reset([]);CycleCount815=0;return;
        }
        var cycles=new List<Cycle815>();
        foreach(var (part,span) in CrushSpansR8){
            if(span.Clock.Interval==0)continue;
            double end=part.End.Role is "EN" or "EX"?part.End.Tick:Math.BitDecrement(part.End.Tick);
            end=Math.Min(end,span.Clock.End);
            if(end>=part.Start.Tick)cycles.Add(new(span.Clock,part.Start.Tick,end,null,part));
        }
        foreach(var ink in Paths){
            if(ink.Pen!="crush"||ink.CrushInterval is not uint step||step==0)continue;
            var run=new CrushRunR8(ink.First,ink.Last,step);
            cycles.Add(new(run,run.First,run.End,ink,null));
        }
        cycles.Sort(static (a,b)=>a.From.CompareTo(b.From));
        CycleCount815=cycles.Count;
        CycleTimes815.Reset(cycles.ToArray());
    }
}

internal sealed partial class PreviewSurface
{
    readonly List<Cycle815> nearby815=[];
    const int CrushFrame815=2048,CrushTrack815=384;
    int crushShare815=CrushTrack815,finalSlice815,finalAllowance815;
    // Rendering runs back to front. Calculate a fair limit in chronological
    // order first so a frozen or reversing future cannot starve nearby notes.
    // The histogram bounds memory independently of song and interval lengths.
    void BudgetCrush815(PerspectiveData data,SightPlane original,List<SightPlane>? slices){
        crushShare815=CrushTrack815;crushRemainingR8=CrushFrame815;
        finalSlice815=int.MaxValue;finalAllowance815=0;
        int count=slices?.Count??1;
        if(!Air||data.CycleCount815==0||count==0||data.CycleCount815<=CrushFrame815/CrushTrack815/count)return;
        Span<int> needs=stackalloc int[CrushTrack815+1];
        needs.Clear();
        int tracks=0,total=0;
        for(int i=0;i<count;i++){
            var p=slices==null?original:slices[i];
            data.CycleTimes815.Collect(p.PaintStart,p.Far,nearby815);
            int before=tracks;
            foreach(var c in nearby815){
                double from=Math.Max(c.From,p.PaintStart),to=Math.Min(c.To,p.Far);
                long first=c.Run.AtOrAfter(from,!p.Passed(from));
                if(first>to)continue;
                if(++tracks>CrushFrame815){
                    // Even one glyph per visible span is over budget. Reserve
                    // all earlier slices, then spend the rest on this slice.
                    finalSlice815=i;finalAllowance815=CrushFrame815-before;
                    crushShare815=1;return;
                }
                int limit=(int)Math.Min(CrushTrack815,1+((long)to-first)/c.Run.Interval);
                needs[limit]++;total+=limit;
            }
        }
        if(total<=CrushFrame815)return;
        int remaining=CrushFrame815;
        for(int k=1;k<=CrushTrack815;k++){
            if(remaining<tracks){crushShare815=k-1;return;}
            remaining-=tracks;tracks-=needs[k];
        }
    }
    void SliceCrush815(int i){
        if(i>finalSlice815)crushRemainingR8=0;
        else if(i==finalSlice815)crushRemainingR8=finalAllowance815;
        else if(i+1==finalSlice815)crushRemainingR8=CrushFrame815-finalAllowance815;
    }
}
