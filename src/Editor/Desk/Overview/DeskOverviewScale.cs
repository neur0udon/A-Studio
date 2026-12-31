namespace AStudio;

internal readonly partial record struct DeskOverviewScale(double Width,long End)
{
    const long Limit=1_000_000_000;
    internal double Left=>12;
    internal double Span=>Math.Max(1,Width-2*Left);
    internal double Right=>Left+Span;
    // Include the last complete bar, the visible range and a cursor placed
    // beyond the last note. The actual meter determines the end of the bar.
    internal static long Extent(long last,double far,long cursor,ImmutableArray<M11.Signature> meters){
        if(!double.IsFinite(far))throw new ArgumentOutOfRangeException(nameof(far));
        double tick=Math.Clamp(Math.Max(Math.Max(last+480d,7680),Math.Max(far,cursor)),0,Limit);
        if(tick>=Limit)return Limit;
        int low=0,high=meters.Length;
        while(low+1<high){
            int mid=low+(high-low)/2;
            if(meters[mid].Tick<=tick)low=mid;else high=mid;
        }
        var m=meters.Length==0?new M11.Signature(0,0,4,4):meters[low];
        double edge=m.Tick+Math.Ceiling((tick-m.Tick)/m.Length)*m.Length;
        return (long)Math.Min(Limit,Math.Ceiling(Math.Max(tick,edge)));
    }

    // Pure arithmetic checks. They may be run by the background test host.
    internal static int Verify(){
        int checks=0;
        void Need(bool ok){
            if(!ok)throw new InvalidDataException("全局时间轴定位不符");
            checks++;
        }
        ImmutableArray<M11.Signature> meters=[new(0,0,4,4),new(7680,4,3,4),new(12000,7,4,4)];
        Need(Extent(0,0,0,[])==7680);
        Need(Extent(7500,100,0,meters)==9120);
        Need(Extent(11520,100,0,meters)==12000);
        Need(Extent(11520,12001,0,meters)==13920);
        Need(Extent(0,0,14000,meters)==15840);
        Need(Extent(Limit,1,0,meters)==Limit);
        foreach(double width in new[]{32d,256,1024.5,1879,4096})
        foreach(long end in new[]{7680L,13920,54321,Limit}){
            var m=new DeskOverviewScale(width,end);
            Need(m.ToTick(-10)==0&&m.ToTick(width+10)==end);
            Need(m.ToTick(m.Left)==0&&m.ToTick(m.Right)==end);
            Need(m.ToX(-1)==m.Left&&m.ToX(end+1)==m.Right);
            Need(m.ToTick(width/2)==(end+1)/2);
            for(int i=0;i<=100;i++){
                long tick=end*i/100;
                Need(m.ToTick(m.ToX(tick))==tick);
            }
        }
        return checks;
    }
}
