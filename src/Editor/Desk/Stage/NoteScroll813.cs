using System.Globalization;
using M11;

namespace AStudio;

// One linear portion of the *note* projection. The pointer, ruler, beat grid
// and hit clock use the original plane even when a rate crosses zero. Clip in
// time before projection so a sustained note can fold back without drawing its
// already judged part. From/To are in chart ticks, velocities in screen depth/t.
internal readonly record struct NoteSlice813(double From,double To,double Origin,double Depth0,double Velocity,double Low) {
    internal double At(double tick)=>Depth0+(tick-Origin)*Velocity;
    internal bool JoinsStart815 {get;init;}
    internal bool JoinsEnd815 {get;init;}
}

// A range stores signed travel and both extrema RELATIVE to its start. It
// permits skipping whole runs lying off-screen even when a later reversal
// brings a distant note back into view. Do not subtract two large song-wide
// prefix sums: a very fast section earlier in the song could erase precision.
internal sealed class NoteScroll813 {
    readonly record struct Span(double End,double Min,double Max){
        internal static Span Join(Span a,Span b)=>new(a.End+b.End,
            Math.Min(a.Min,a.End+b.Min),Math.Max(a.Max,a.End+b.Max));
    }
    internal TempoText81 Table{get;}
    readonly long[] ticks;
    readonly double[] speed;
    readonly Span[] spans;
    readonly int leaves;
    internal bool Normal=>ticks.Length==1&&speed[0]==1;
    internal NoteScroll813(TempoText81 table){
        Table=table;
        double basis=table.BaseBpm813??throw new InvalidDataException("物件滚速缺少基准 BPM。");
        var positions=new List<long>();
        var values=new List<double>();
        foreach(var t in table.Tempos){
            // This bound only guards the rendering arithmetic (up to 10^9 t).
            // The project retains every original finite input without rounding.
            double v=Math.Clamp(t.Bpm/basis,-1e280,1e280);
            if(values.Count!=0&&values[^1]==v)continue;
            positions.Add(t.Tick);values.Add(v);
        }
        ticks=[..positions];speed=[..values];
        int n=1;while(n<ticks.Length)n*=2;
        leaves=n;spans=new Span[2*n];
        for(int i=0;i<ticks.Length;i++){
            double distance=(End(i)-ticks[i])*speed[i];
            spans[n+i]=new(distance,Math.Min(0,distance),Math.Max(0,distance));
        }
        for(int i=n-1;i>0;i--)spans[i]=Span.Join(spans[2*i],spans[2*i+1]);
    }
    long End(int i)=>i+1<ticks.Length?ticks[i+1]:DeskMotion.Limit;
    internal double Value(double tick){
        var a=Table.Tempos;
        int lo=0,hi=a.Length;
        while(lo+1<hi){
            int mid=(lo+hi)/2;
            if(a[mid].Tick<=tick)lo=mid;else hi=mid;
        }
        return a[lo].Bpm;
    }
    internal string Caption(double tick){
        var rate=Value(tick);
        return rate==Table.BaseBpm813?"":"  ·  物件 "+rate.ToString("G10",CultureInfo.InvariantCulture);
    }

    // MGXC uses a single positive master clock and dimensionless TIL values.
    // Older songs with real tempo changes retain their original judgement clock.
    internal static NoteScroll813? Read(byte[] raw,Timing clock){
        if(clock.Tempos.Length==0||clock.Tempos[0].Tick!=0)return null;
        double basis=clock.Tempos[0].Value;
        if(clock.Tempos.Any(t=>t.Value!=basis)||!(basis>0))return null;
        var events=MargreteTiming81.ReadMotion813(raw);
        if(events.Length==0)return null;
        var bpms=new List<(long Tick,double Bpm)>();
        int k=0;
        double rate=basis;
        foreach(long at in clock.Tempos.Select(t=>t.Tick).Concat(events.Select(e=>e.Tick)).Distinct().Order()){
            if(k<events.Length&&at==events[k].Tick){
                double ratio=events[k++].Ratio;
                rate=ratio*basis;
                if(!double.IsFinite(rate)||rate==0&&ratio!=0)return null;
            }
            if(at<0||at>DeskMotion.Limit)continue;
            bpms.Add((at,rate));
        }
        var meters=clock.Measures.Select(m=>(Bar:checked((int)m.Bar),m.Top,m.Bottom)).ToList();
        if(meters.Count==0||meters[0].Bar>0)meters.Insert(0,(0,4,4));
        return new NoteScroll813(new TempoText81([..bpms],[..meters]){BaseBpm813=basis});
    }

    // Produce chronological visible intervals. Each exact rate boundary belongs
    // to the incoming interval once. Negative travel may put an unjudged note
    // below the judgement line, but never project through the camera plane.
    internal void Project(SightPlane plane,double last,List<SightPlane> result){
        result.Clear();
        if(last<=plane.Start||!(plane.Range>0))return;
        double r=(plane.NearY-plane.Height)/(plane.NearY-plane.Horizon);
        double low=Math.Max(-.20,RoadCamera91.Invert(r,Math.Max(8,plane.SkyTop)*plane.HeightStep));
        double bottom=low*plane.Range,top=plane.Range;
        Walk(1,0,leaves,plane,last,low,bottom,top,0,result);
    }
    double Walk(int node,int first,int stop,SightPlane p,double last,double low,double bottom,double top,
                double travel,List<SightPlane> result){
        if(first>=ticks.Length||ticks[first]>last||End(stop-1)<=p.Start)return travel;
        var limits=spans[node];
        if(ticks[first]>=p.Start&&(travel+limits.Min>top||travel+limits.Max<bottom))
            return travel+limits.End;
        if(stop-first>1){
            int mid=(first+stop)/2;
            var next=Walk(2*node,first,mid,p,last,low,bottom,top,travel,result);
            return Walk(2*node+1,mid,stop,p,last,low,bottom,top,next,result);
        }
        double a=Math.Max(ticks[first],p.Start),b=End(first),v=speed[first];
        double end=travel+(b-a)*v;
        double lower=a,upper=first+1<ticks.Length?Math.BitDecrement(b):b;
        if(v!=0){
            double t0=a+(bottom-travel)/v,t1=a+(top-travel)/v;
            lower=Math.Max(lower,Math.Min(t0,t1));
            upper=Math.Min(upper,Math.Max(t0,t1));
        }
        if(lower<=upper&&lower<=last&&upper>p.Start){
            var slice=new NoteSlice813(lower,upper,a,travel/top,v/top,low);
            if(result.Count>0&&lower==a&&upper>lower&&result[^1].Motion813 is {} prior&&
               prior.From<prior.To&&Math.BitIncrement(prior.To)==lower&&
               Math.Abs(prior.At(lower)-slice.Depth0)<1e-7){
                result[^1]=result[^1] with{Motion813=prior with{JoinsEnd815=true}};
                slice=slice with{JoinsStart815=true};
            }
            result.Add(p with{Motion813=slice});
        }
        return end;
    }
}
