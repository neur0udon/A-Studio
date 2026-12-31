using System.Numerics;
using System.Runtime.CompilerServices;

namespace AStudio;

// Compute meter starts from bar counts, never by rounding the previous tick.
// A fixed integer origin and an integer grid step stay on the fast path.
internal readonly record struct MeterOrigin(BigInteger Numerator,BigInteger Denominator)
{
    internal static MeterOrigin Zero=>new(0,1);
    internal MeterOrigin AddBars(long bars,int top,int bottom){
        var num=Numerator*bottom+Denominator*bars*top*1920;
        var den=Denominator*bottom;
        var gcd=BigInteger.GreatestCommonDivisor(num,den);
        return new(num/gcd,den/gcd);
    }
    static double Ratio(BigInteger n,BigInteger d){
        if(n.IsZero)return 0;
        if(n<=9007199254740992L&&d<=9007199254740992L)return (double)n/(double)d;
        int exponent=checked((int)(n.GetBitLength()-d.GetBitLength()));
        if(exponent>=0?n<(d<<exponent):(n<<-exponent)<d)exponent--;
        int shift=52-exponent;
        if(shift>=0)n<<=shift;else d<<=-shift;
        BigInteger q=BigInteger.DivRem(n,d,out var r);
        if(2*r>d||2*r==d&&!q.IsEven)q++;
        return Math.ScaleB((double)q,-shift);
    }
    internal double Tick=>Ratio(Numerator,Denominator);
    internal double Middle(long k,long scale){
        if(Denominator.IsOne&&Numerator<=1_000_000_001)
            return ((long)Numerator*scale+(2*k+1)*960d)/scale;
        return Ratio(Numerator*scale+Denominator*(2*k+1)*960,Denominator*scale);
    }
    internal long Mark(long k=0,long scale=1){
        if(Denominator.IsOne&&k>=0&&k<2_000_000_000_000_000L)
            return checked((long)Numerator+(k*3840+scale)/(2*scale));
        var n=Numerator*scale+Denominator*k*1920;
        var d=Denominator*scale;
        return checked((long)((2*n+d)/(2*d)));
    }
    internal long Nearest(long anchor,long scale){
        var n=(Denominator*anchor-Numerator)*scale;
        var d=Denominator*1920;
        return checked((long)((2*n+d)/(2*d)));
    }
}

internal sealed class MeterOrigins
{
    static readonly ConditionalWeakTable<M11.Timing,MeterOrigins> cache=new();
    internal static MeterOrigins For(M11.Timing time)=>cache.GetValue(time,static t=>new MeterOrigins(t));
    internal readonly ImmutableArray<M11.Signature> Marks;
    internal readonly MeterOrigin[] Start;
    MeterOrigins(M11.Timing time){
        var source=time.Measures;
        Start=new MeterOrigin[source.Length];
        var normalized=ImmutableArray.CreateBuilder<M11.Signature>(source.Length);
        MeterOrigin current=MeterOrigin.Zero;
        for(int i=0;i<source.Length;i++){
            if(i>0){
                var last=source[i-1];
                current=current.AddBars(source[i].Bar-last.Bar,last.Top,last.Bottom);
            }
            Start[i]=current;
            normalized.Add(source[i] with{Tick=current.Tick});
        }
        Marks=normalized.MoveToImmutable();
    }
    internal int At(double tick){
        int lo=0,hi=Marks.Length;
        while(lo+1<hi){
            int mid=lo+(hi-lo)/2;
            if(Marks[mid].Tick<=tick)lo=mid;else hi=mid;
        }
        return lo;
    }
    internal double Half(double raw,int units){
        int index=At(raw);
        var m=Marks[index];
        if(units==0||GridDensity.Fine(m.Bottom,units))return Math.Floor(raw)+.5;
        long den=(long)m.Bottom*units;
        long k=(long)Math.Floor((raw-m.Tick)*den/1920d);
        return Start[index].Middle(k,den);
    }
    internal long Nearest(double raw,int units){
        int index=At(raw);
        var m=Marks[index];
        if(units==0||GridDensity.Fine(m.Bottom,units))return checked((long)Math.Round(raw,MidpointRounding.AwayFromZero));
        long den=(long)m.Bottom*units;
        long k=(long)Math.Floor((raw-m.Tick)*den/1920d);
        var basis=Start[index];
        if(raw>=basis.Middle(k,den))k++;
        return basis.Mark(k,den);
    }
}
internal sealed partial class Document
{
    internal MeterOrigins ExactMeters=>MeterOrigins.For(clock);
}
