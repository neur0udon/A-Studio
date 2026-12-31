namespace AStudio;

// Completed runs contribute prefix sums; for an unfinished run the exact
// count follows from its stride. A one-tick Crush spanning an entire project
// costs one interval, not one row per tick. Only the five-digit display clips.
internal sealed class ComboTimeline815
{
    readonly record struct Finish(long Tick,long Count);
    readonly record struct Series(long From,long To,int Step);
    readonly List<Finish> completed=[];
    readonly List<Series> unfinished=[];
    readonly TimelineIndex815<Series> index=new(static x=>x.From,static x=>x.To-1);
    readonly List<Series> visible=[];
    internal bool IsEmpty=>completed.Count==0;
    internal long Total=>IsEmpty?0:completed[^1].Count;
    internal void Add(long at)=>completed.Add(new(at,1));

    internal long AddRun(long from,long through,int step){
        long count=1+(through-from)/step,last=from+(count-1)*step;
        completed.Add(new(last,count));
        if(count>1)unfinished.Add(new(from,last,step));
        return last;
    }

    internal void Seal(){
        if(unfinished.Count!=0){
            unfinished.Sort(static (a,b)=>a.From.CompareTo(b.From));
            index.Reset(unfinished.ToArray());
            unfinished.Clear();
            unfinished.TrimExcess();
        }
        completed.Sort(static (a,b)=>a.Tick.CompareTo(b.Tick));
        long count=0;
        for(int i=0;i<completed.Count;i++){
            var item=completed[i];
            count+=item.Count;
            completed[i]=new(item.Tick,count);
        }
    }

    internal long At(double tick){
        if(IsEmpty)return 0;
        int lo=0,hi=completed.Count;
        while(lo<hi){
            int m=(lo+hi)/2;
            if(completed[m].Tick<=tick)lo=m+1;else hi=m;
        }
        long count=lo==0?0:completed[lo-1].Count;
        double floor=Math.Floor(tick);
        index.Collect(floor,floor,visible);
        foreach(var run in visible)count+=1+((long)floor-run.From)/run.Step;
        return count;
    }
}
