namespace AStudio;

// Project codes 0..7 stay byte-compatible. The other shapes are RPE id + 4.
// RPE 1..3 already exist. On spatial paths, both axes must use the sine.
internal static partial class PenCurve {
    internal static bool Valid813(string pen,int code)=>code==0||
        pen is "slide" or "line" or "crush"&&
        ((uint)code<NamesFor(pen).Length||code is >=8 and <=33);

    internal static string Label813(int code)=>code switch{
        >=0 and <8=>AirNames[code],
        >=8 and <=33=>$"R{code-4:00}",
        _=>"?"
    };

    // Delay menu construction until the legacy names on PenCurve are initialized.
    static class MenuCache813 {
        internal static readonly (int[] Order,string[] Names) Ground=MakeMenu813(false),Sky=MakeMenu813(true);
    }
    internal static (int[] Order,string[] Names) Menu813(string pen)=>CornerR5.Spatial(pen)?MenuCache813.Sky:MenuCache813.Ground;
    static (int[],string[]) MakeMenu813(bool sky){
        int[] legacy=sky?[3,0,1,2,5,4,7,6]:[3,0,1,2];
        int[] codes=[..legacy,..Enumerable.Range(8,26)];
        string Title(int code){
            int id=code switch{
                0=>1,1 when !sky=>2,2 when !sky=>3,5=>2,6=>3,>=8=>code-4,_=>0
            };
            if(id!=0)return (code<8?AirNames[code]+"  ·  ":"")+$"R{id:00}  {RpeEase813.Name(id)}";
            return code switch{
                1=>"Si  ·  X 缓出 / Z 线性",2=>"So  ·  X 缓入 / Z 线性",
                3=>"B  ·  平滑",4=>"SiSo  ·  X 缓出 / Z 缓入",_=>"SoSi  ·  X 缓入 / Z 缓出"
            };
        }
        return (codes,codes.Select(Title).ToArray());
    }
    internal static bool CanOvershoot813(int code)=>code is 24 or 25 or 27 or 28 or 29 or 33;
    // Include extrema and bounce corners exactly. Circular variants need a
    // denser parameter grid near a vertical tangent, even on very short notes.
    internal const int MaxSamples813=192;
    internal static int Grid813(Span<double> buffer,int code,double lo,double hi,int count){
        int id=code-4,n=0;
        buffer[n++]=lo;
        for(int k=1;k<count;k++){
            double f=k/(double)count;
            f=id switch{
                18=>f*f,19=>f*(2-f),
                22=>.5+(f-.5)*Math.Abs(2*f-1),
                _=>f
            };
            buffer[n++]=lo+(hi-lo)*f;
        }
        foreach(double t in RpeEase813.Breaks(id))
            if(t>lo&&t<hi)buffer[n++]=t;
        buffer[n++]=hi;
        var times=buffer[..n];
        times.Sort();
        int used=1;
        for(int i=1;i<n;i++)if(times[i]-times[used-1]>1e-13)times[used++]=times[i];
        times[used-1]=hi;
        return used;
    }
    internal static (double X,double Z) OnPath813(PenNode a,PenNode b,int code,double progress){
        if(!CanOvershoot813(code))return Sample(code,progress);
        double t=Weight(code,progress);
        if(t<0||t>1)t=CurveBounds813.For(a,b).Limit(t);
        return (t,t);
    }
}

// For a rebound the position, width and altitude must all be feasible at the
// same progress. Restrict only the excess, preserving direction and endpoints.
internal readonly record struct CurveBounds813(double Low,double High) {
    internal static readonly CurveBounds813 Free=new(double.NegativeInfinity,double.PositiveInfinity);
    internal double Limit(double value)=>Math.Clamp(value,Low,High);
    internal static CurveBounds813 For(PenNode a,PenNode b){
        double low=double.NegativeInfinity,high=double.PositiveInfinity;
        void Keep(double x,double y,double min,double max){
            if(x==y)return;
            double lo=(min-x)/(y-x),hi=(max-x)/(y-x);
            low=Math.Max(low,Math.Min(lo,hi));high=Math.Min(high,Math.Max(lo,hi));
        }
        if(a.Width==0||b.Width==0)Keep(a.AxisX,b.AxisX,.5,15.5);
        else{
            Keep(a.LaneX,b.LaneX,0,15);
            Keep(a.LaneX+a.Width,b.LaneX+b.Width,1,16);
            Keep(a.Width,b.Width,1,16);
        }
        Keep(a.HeightZ,b.HeightZ,0,8);
        // A legacy out-of-range endpoint must never be silently moved.
        return new(Math.Min(0,low),Math.Max(1,high));
    }
}
