using Avalonia;
using Avalonia.Media;
using System.Globalization;

namespace AStudio;

internal sealed partial class PreviewSurface
{
    // The track, rails, and judge retain the original desktop palette.
    static double JudgeRadius110(double height)=>Math.Clamp(height*.0039,1.25,7);

    // The same tempo grid drives placement and drawing. A half measure
    // differs from half a beat, especially after a meter change.
    // Colour repeats within each beat. Width still marks measure fractions
    // when they fall between beats in meters such as 3/4 or 6/8.
    static readonly IBrush BeatInk81=B("2FD5DE"),HalfInk81=B("56CF86"),QuarterInk81=B("CD7883");
    static Pen[] Accents81(double weight)=>[new(BeatInk81,weight),new(HalfInk81,weight),new(QuarterInk81,weight)];
    static readonly Pen[] HalfMeasureR3=Accents81(2.55),QuarterMeasureR3=Accents81(1.85);
    static readonly Pen PairBar81=new(B("865C34"),1),Bar=new(BeatInk81,3.4),
        Beat=new(BeatInk81,1.6),HalfBeat110=new(HalfInk81,1.3),QuarterBeat81=new(QuarterInk81,1.05),
        Mark=new(B("645F7D"),.85),FineMark110=new(B("4E4A62"),.77);

    static Pen GridPenR3(GridMark mark,int divisions,double gap){
        if(mark.IsBar)return Bar;
        long d=Math.Max(1,divisions);
        // A dense, per-tick sample may use Part=1 only as a placeholder.
        // The real numbered beats are still valid at every density.
        if(mark.IsBeat||!GridDensity.Fine(mark.Bottom,divisions)){
            long q=mark.Beat*d+mark.Part,n=mark.Top*d;
            int accent=mark.IsBeat?0:2L*mark.Part==d?1:2;
            if(2*q==n)return HalfMeasureR3[accent];
            if(4*q==n||4*q==3*n)return QuarterMeasureR3[accent];
            if(mark.IsBeat)return Beat;
            if(accent==1)return HalfBeat110;
            if(4L*mark.Part==d||4L*mark.Part==3*d)return QuarterBeat81;
        }
        return gap<8?FineMark110:Mark;
    }
    static readonly IBrush BarInk110=B("9DEBF1"),TimeInk110=B("C2D9EC");

    void RoadNumbers110(DrawingContext g,GridMark mark,Point left,Point right,double width){
        // Keep both inner edges fixed regardless of digit count. On a narrow
        // screen omit a value that cannot fit instead of clipping the digits.
        double room=Math.Min(left.X,width-right.X);
        bool compact=room<68;
        double pad=compact?8:14;
        var number=Label((1+mark.Bar).ToString("000",CultureInfo.InvariantCulture),
                         compact?11:13,BarInk110,true);
        if(number.Width+pad+2<=room)
            number.Draw(g,new Point(left.X-pad-number.Width,left.Y-number.Height*.5));
        var tick=Label(mark.Tick.ToString(CultureInfo.InvariantCulture),
                       compact?10:12,TimeInk110,true);
        if(tick.Width+pad+2<=room)
            tick.Draw(g,new Point(right.X+pad,right.Y-tick.Height*.5));
    }

    // Every BPM row starts a new pair, even if its value is unchanged.
    // Seek directly to the active row. A missing initial BPM still starts at 0.
    static long NextPair813(M11.Timing time,long first){
        var rows=time.Tempos;
        int lo=0,hi=rows.Length;
        while(lo<hi){
            int mid=lo+(hi-lo)/2;
            if(rows[mid].Tick<=first)lo=mid+1;else hi=mid;
        }
        long anchor=lo==0?0:Math.Max(0,rows[lo-1].Tick);
        if(anchor==first)return anchor;
        long reset=lo<rows.Length?rows[lo].Tick:long.MaxValue;
        var meters=MeterOrigins.For(time);
        int source=meters.At(anchor);
        // A rational meter boundary can round down to the anchor as a double.
        if(source>0&&meters.Start[source].Numerator>anchor*meters.Start[source].Denominator)source--;
        var m=meters.Marks[source];
        if(source+1==meters.Marks.Length){
            // An unrounded tick >= first - 1/2 lands on or after first.
            long twicePair=7680L*m.Top;
            long count=((2*(first-anchor)-1)*m.Bottom+twicePair-1)/twicePair;
            return Math.Min(reset,anchor+(count*twicePair+m.Bottom)/(2L*m.Bottom));
        }

        // Preserve the anchor's exact fraction of a measure across signatures.
        // Only round the final tick, so odd denominators never accumulate drift.
        var start=meters.Start[source];
        var scale=start.Denominator*1920*m.Top;
        var whole=System.Numerics.BigInteger.DivRem(
            (anchor*start.Denominator-start.Numerator)*m.Bottom,scale,out var phase);
        long originBar=m.Bar+(long)whole;
        long TickAt(long bar){
            int a=source,b=meters.Marks.Length;
            while(a+1<b){
                int mid=a+(b-a)/2;
                if(meters.Marks[mid].Bar<=bar)a=mid;else b=mid;
            }
            var target=meters.Marks[a];
            var basis=meters.Start[a];
            if(phase.IsZero)return basis.Mark((bar-target.Bar)*target.Top,target.Bottom);
            var d=scale*target.Bottom;
            var n=((bar-target.Bar)*scale+phase)*1920*target.Top;
            return new MeterOrigin(basis.Numerator*d+n*basis.Denominator,basis.Denominator*d).Mark();
        }
        long visible=DeskOverviewScale.BarAt110(meters,first);
        long bar=originBar+2*Math.Max(0,(visible-originBar)/2);
        long tick=TickAt(bar);
        return Math.Min(reset,tick<first?TickAt(bar+2):tick);
    }

    static int DrawPairs813(DrawingContext g,M11.Timing time,SightPlane p,double judgeTop){
        int drawn=0;
        double last=double.PositiveInfinity;
        long first=(long)Math.Ceiling(p.Start);
        while(first<=p.Far){
            long tick=NextPair813(time,first);
            if(tick>p.Far)break;
            var l=p.Project(tick,0);
            if(l.Y+PairBar81.Thickness*.5<judgeTop&&last-l.Y>=2){
                g.DrawLine(PairBar81,l,p.Project(tick,16));
                last=l.Y;
                drawn++;
            }
            // Jump over subpixel rows. The next lookup still observes every
            // intervening reset, including those hidden by the judgment line.
            double y=Math.Min(judgeTop-PairBar81.Thickness*.5,last-2);
            if(y<p.Horizon)break;
            first=Math.Max(tick+1,(long)Math.Floor(p.UnderPointer(y)));
        }
        return drawn;
    }

    int DrawArcadeGrid110(DrawingContext g,PerspectiveData data,SightPlane p){
        if(!Editing||p.Far<=p.Start)return 0;
        int drawn=0;
        double last=double.PositiveInfinity,textY=last,barY=last,halfY=last,quarterY=last,beatY=last,midY=last,subY=last;
        double judgeTop=p.NearY-1.55*JudgeRadius110(p.Height)-.5;
        if(!ShowLines)return DrawPairs813(g,data.Time,p,judgeTop);
        foreach(ref readonly var mark in Lines(data,p)){
            if(mark.Tick>p.Far)break;
            var l=p.Project(mark.Tick,0);
            // Thin by rank in projected space. A nearby subdivision can never
            // displace a beat or bar. Snap itself still sees the complete grid.
            double gap=last-l.Y;
            var ink=GridPenR3(mark,data.Divisions,gap);
            bool half=ink.Thickness==HalfMeasureR3[0].Thickness,quarter=ink.Thickness==QuarterMeasureR3[0].Thickness;
            bool hide=mark.IsBar?barY-l.Y<4.5:half?halfY-l.Y<4:
                quarter?quarterY-l.Y<3.5:mark.IsBeat?beatY-l.Y<3:
                ink==HalfBeat110?midY-l.Y<4:ink==QuarterBeat81?subY-l.Y<4:gap<4;
            if(hide)continue;
            var r=p.Project(mark.Tick,16);
            // The gold judgement line stays clear when it coincides with a
            // grid mark. Keep the ticks outside the rails at the bar start.
            if(l.Y+ink.Thickness*.5<judgeTop)g.DrawLine(ink,l,r);
            if(mark.IsBar||half)halfY=l.Y;
            if(mark.IsBar||half||quarter)quarterY=l.Y;
            if(mark.IsBeat||half||quarter)beatY=l.Y;
            if(mark.IsBeat||half||quarter||ink==HalfBeat110)midY=l.Y;
            if(ink!=Mark&&ink!=FineMark110)subY=l.Y;
            if(mark.IsBar){
                barY=l.Y;
                double reach=Math.Min(9,Math.Max(4,(r.X-l.X)*.019));
                g.DrawLine(Bar,new Point(l.X-reach,l.Y),l);
                g.DrawLine(Bar,r,new Point(r.X+reach,r.Y));
                if(textY-l.Y>=20){
                    RoadNumbers110(g,mark,l,r,p.Width);
                    textY=l.Y;
                }
            }
            last=l.Y;
            drawn++;
        }
        return drawn;
    }
}
