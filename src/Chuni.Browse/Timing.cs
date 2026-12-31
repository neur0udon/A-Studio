namespace M11;

public readonly record struct Tempo(long Tick,double Value);
public readonly record struct Signature(double Tick,long Bar,int Top,int Bottom)
{
    public double Beat => 1920d/Bottom;
    public double Length => Beat*Top;
}
public sealed class Timing
{
    public readonly Signature[] Measures;
    public readonly Tempo[] Tempos;
    public Timing(IEnumerable<Meter> meters,IEnumerable<Tempo> tempos)
    {
        var list=new List<Signature>();
        foreach(var m in meters)
        {
            double tick=0;
            if(list.Count>0)
            {
                var prev=list[^1];
                tick=prev.Tick+(m.Bar-prev.Bar)*prev.Length;
            }
            list.Add(new(tick,m.Bar,m.Top,m.Bottom));
        }
        Measures=list.ToArray();
        Tempos=tempos.GroupBy(x=>x.Tick).OrderBy(x=>x.Key).Select(x=>x.Last()).ToArray();
        if(Tempos.Any(x=>!(x.Value>0) || !double.IsFinite(x.Value))) throw new InvalidDataException("BPM 不合法");
    }
    public int Index(double tick)
    {
        int lo=0,hi=Measures.Length;
        while(lo+1<hi){ int mid=(lo+hi)/2;if(Measures[mid].Tick<=tick)lo=mid;else hi=mid; }
        return lo;
    }
    public double? Bpm(double tick)
    {
        int lo=0,hi=Tempos.Length;
        while(lo<hi){int mid=(lo+hi)/2;if(Tempos[mid].Tick<=tick) lo=mid+1;else hi=mid;}
        return lo==0?null:Tempos[lo-1].Value;
    }
}
