namespace AStudio;

internal static class RunsR5 {
    // End is exclusive for segments and inclusive for vertices.
    internal readonly record struct Run(int First,int End,bool Selected);
    internal static Run[] Split(int segmentCount,IEnumerable<int> selection){
        ArgumentOutOfRangeException.ThrowIfNegative(segmentCount);
        ArgumentNullException.ThrowIfNull(selection);
        var runs=new List<Run>();
        int next=0;
        foreach(int segment in selection.Distinct().Order()){
            if(segment<0||segment>=segmentCount)throw new ArgumentOutOfRangeException(nameof(selection));
            if(next<segment)runs.Add(new(next,segment,false));
            next=segment+1;
            if(runs.Count>0&&runs[^1].Selected)runs[^1]=runs[^1] with{End=next};
            else runs.Add(new(segment,next,true));
        }
        if(next<segmentCount)runs.Add(new(next,segmentCount,false));
        return [..runs];
    }
    // Entry at a corner belongs to its last instantaneous step. A split
    // may leave that step at the start of a new path, still carrying a hit.
    internal static int Owner(long[] times,long tick){
        if(times.Length<2||tick<times[0]||tick>times[^1])return -1;
        int a=0,b=times.Length;
        while(a<b){
            int i=a+(b-a)/2;
            if(times[i]<=tick)a=i+1;else b=i;
        }
        return times[a-1]==tick?a-2:a-1;
    }
}
