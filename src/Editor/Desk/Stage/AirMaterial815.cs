using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using M11;

namespace AStudio;

internal sealed partial class PreviewSurface {
    // Cache the palette, including explicit Crush decoration colours. Only the
    // rail takes the tint. A Crush judgement always has its own violet face.
    sealed class AirCoat815 {
        internal readonly IBrush Mist,Glow,Edge,Body,Core;
        internal readonly Pen Rib;
        internal AirCoat815(string rgb,string body,string core){
            var c=Color.Parse("#"+rgb);
            IBrush Layer(byte alpha)=>new ImmutableSolidColorBrush(Color.FromArgb(alpha,c.R,c.G,c.B));
            Mist=Layer(24);Glow=Layer(51);Edge=Layer(130);
            Body=B(body);Core=B(core);
            Rib=new Pen(B("98F9EBFF"),1.05);
        }
        internal static readonly AirCoat815 Green=new("18FA77","E627F987","D8FFDF");
        internal static readonly AirCoat815 Violet=new("A443FF","DF8934EF","F6D89CFF");
        static readonly string[] Tints=["FF535F","FF943D","FFE255","C2EF54","54DF85","ADEBFF","53CEFF",
            "4489FF","425CEF","8D65FF","CA67F4","FF88BE","FFFFFF","181820"];
        static readonly AirCoat815[] Colors=Tints.Select(rgb=>new AirCoat815(rgb,rgb,"6BFFFFFF")).ToArray();
        internal static AirCoat815 Crush(int tint)=>tint is >=1 and <=14?Colors[tint-1]:Violet;
        internal static readonly IBrush TransparentGuide=B("559ECBEE");
        internal static readonly Pen Selection=new(B("F4F4FFEF"),1.65,lineJoin:PenLineJoin.Round);
    }

    readonly record struct AirKnot815(Point At,Vector Normal,double Radius,double Tick,double Scale);

    // A transverse normal also works for a horizontal segment and a reversed
    // scroll. Fill each translucent layer once to avoid dots at sample joins.
    static StreamGeometry AirBand815(ReadOnlySpan<AirKnot815> track,double width,bool flatStart,bool flatEnd){
        static Vector Side(AirKnot815 p,double factor)=>p.Normal*Math.Max(.59,p.Radius*factor);
        var mesh=new StreamGeometry();
        using var path=mesh.Open();
        path.SetFillRule(FillRule.NonZero);
        var a=track[0];var b=track[^1];
        var left=Side(a,width);var right=Side(b,width);
        path.BeginFigure(a.At+left,true);
        for(int i=1;i<track.Length;i++)path.LineTo(track[i].At+Side(track[i],width));
        if(flatEnd)path.LineTo(b.At-right);
        else{
            var tip=b.At+new Vector(right.Y,-right.X);
            path.QuadraticBezierTo(tip+right,tip);
            path.QuadraticBezierTo(tip-right,b.At-right);
        }
        for(int i=track.Length-2;i>=0;i--)path.LineTo(track[i].At-Side(track[i],width));
        if(!flatStart){
            var tip=a.At+new Vector(-left.Y,left.X);
            path.QuadraticBezierTo(tip-left,tip);
            path.QuadraticBezierTo(tip+left,a.At+left);
        }
        path.EndFigure(true);
        return mesh;
    }

    // Etchings are tied to chart ticks, not the visible start of the path.
    // Thin by powers of two when foreshortened and bound work on dense spans.
    static void CrushRibs815(DrawingContext g,ReadOnlySpan<AirKnot815> track,Pen ink){
        int remaining=96;
        for(int i=1;i<track.Length&&remaining>0;i++){
            var a=track[i-1];var b=track[i];
            double dt=b.Tick-a.Tick;
            if(dt<=0)continue;
            var delta=new Vector(b.At.X-a.At.X,b.At.Y-a.At.Y);
            double length=delta.Length;
            if(length<.001)continue;
            var normal=new Vector(-delta.Y/length,delta.X/length);
            double stride=30;
            while(stride*length<dt*5)stride*=2;
            for(double t=(Math.Floor(a.Tick/stride)+1)*stride;t<=b.Tick&&remaining>0;t+=stride){
                // Perspective-correct interpolation between projected vertices.
                double u=(t-a.Tick)/dt,f=u*a.Scale/((1-u)*b.Scale+u*a.Scale);
                double r=a.Radius+(b.Radius-a.Radius)*f;
                if(r<2.2)continue;
                var center=a.At+delta*f;
                var half=normal*(r*.86);
                g.DrawLine(ink,center-half,center+half);
                remaining--;
            }
        }
    }

    static void PaintAirBand815(DrawingContext g,ReadOnlySpan<AirKnot815> track,bool crush,int tint,
                                bool selected,bool flatStart,bool flatEnd){
        var coat=crush?AirCoat815.Crush(tint):AirCoat815.Green;
        var rim=selected?AirCoat815.Selection:null;
        if(tint==35){
            g.DrawGeometry(AirCoat815.TransparentGuide,rim,AirBand815(track,.28,flatStart,flatEnd));
            return;
        }
        g.DrawGeometry(coat.Mist,null,AirBand815(track,crush?1.65:2.35,flatStart,flatEnd));
        g.DrawGeometry(coat.Glow,null,AirBand815(track,crush?1.33:1.72,flatStart,flatEnd));
        g.DrawGeometry(coat.Edge,rim,AirBand815(track,crush?1.06:1.18,flatStart,flatEnd));
        g.DrawGeometry(coat.Body,null,AirBand815(track,crush?.86:.76,flatStart,flatEnd));
        g.DrawGeometry(coat.Core,null,AirBand815(track,crush?.44:.32,flatStart,flatEnd));
        if(crush)CrushRibs815(g,track,coat.Rib);
    }

    void PaintAirRail815(DrawingContext g,SightPlane p,ReadOnlySpan<RailPoint> samples,ReadOnlySpan<double> ticks,
                         bool crush,int tint,bool selected,bool flatStart,bool flatEnd){
        // Two consecutive time slices meet at the same projected point.
        // Cover the outside of a turn without rounding a clipped viewport end.
        if(p.Motion813 is {} motion){
            if(flatStart&&motion.JoinsStart815&&ticks[0]==motion.From){
                flatStart=false;
                AirJoins815++;
            }
            if(flatEnd&&motion.JoinsEnd815&&ticks[^1]==motion.To){
                flatEnd=false;
                AirJoins815++;
            }
        }
        double scale=Math.Clamp(p.Across/780,.82,1.45);
        Span<AirKnot815> track=stackalloc AirKnot815[samples.Length];
        int n=0;
        for(int i=0;i<samples.Length;i++){
            var s=samples[i];var center=s.Stripe(0);
            double radius=crush?Math.Clamp(Math.Min(10.8*s.Z*scale,(s.R-s.L)*.34),1.55,18):
                Math.Clamp(4.55*s.Z*scale,1.48,8);
            var next=new AirKnot815(center,default,radius,ticks[i],s.Z);
            if(n==0){track[n++]=next;continue;}
            var last=track[n-1];
            var delta=new Vector(center.X-last.At.X,center.Y-last.At.Y);
            double length=delta.Length;
            if(length<.001){track[n-1]=next with{Normal=last.Normal};continue;}
            var side=new Vector(-delta.Y/length,delta.X/length);
            if(n==1)track[0]=last with{Normal=side};
            else{
                double dot=side.X*last.Normal.X+side.Y*last.Normal.Y;
                if(dot<-.25){
                    // A screen-space turnaround has two different normals.
                    // End the incoming stroke here and overlap the round caps.
                    PaintAirBand815(g,track[..n],crush,tint,selected,flatStart,false);
                    flatStart=false;
                    track[0]=last with{Normal=side};
                    n=1;
                }else track[n-1]=last with{Normal=(last.Normal+side)*(1/Math.Max(1.15,1+dot))};
            }
            track[n++]=next with{Normal=side};
        }
        if(n>=2)PaintAirBand815(g,track[..n],crush,tint,selected,flatStart,flatEnd);
        else if(n==1){
            // A stopped scroll can put a whole level sustain on one point.
            var a=track[0];
            var fill=tint==35?AirCoat815.TransparentGuide:crush?AirCoat815.Crush(tint).Body:LineBright;
            g.DrawEllipse(fill,selected?Outline:null,a.At,a.Radius*.7,a.Radius*.7);
        }
    }

    // Follow the same native Bezier sampling as PaintNativeCrushR8, including
    // non-uniform control times. Clip before projection on every motion slice.
    void PaintNativeAir815(DrawingContext g,SightPlane p,SpanNote span,int tint){
        if(span.Hidden||tint==35&&(p.InPlayback||!Editing))return;
        static RailPoint Project(SightPlane plane,PathPoint v){
            var a=plane.Project(v.Tick,v.X,v.Height);
            return new(a.X,plane.Project(v.Tick,v.X+v.Width,v.Height).X,a.Y,plane.Scale(v.Tick));
        }
        int parts=RibbonParts(p,span),n=0;
        Span<RailPoint> trace=stackalloc RailPoint[parts+1];
        Span<double> ticks=stackalloc double[parts+1];
        var prior=PathPoint.Of(span.Start);
        bool flatStart=false;
        for(int i=1;i<=parts;i++){
            var next=PathPoint.Sample(span,i/(double)parts);
            if(!p.Passed(Math.Max(prior.Tick,next.Tick))&&Math.Min(prior.Tick,next.Tick)<=p.Far){
                if(n==0){
                    var a=prior.Clip(next,p);
                    flatStart=prior.Tick!=a.Tick||p.InPlayback&&a.Tick<=p.Start;
                    trace[n]=Project(p,a);ticks[n++]=a.Tick;
                }
                var b=next.Clip(prior,p);
                trace[n]=Project(p,b);ticks[n++]=b.Tick;
                if(i==parts||next.Tick!=b.Tick||p.Passed(next.Tick)){
                    PaintAirRail815(g,p,trace[..n],ticks[..n],span.Start.Kind==Kind.Crush,tint,false,
                        flatStart,next.Tick!=b.Tick||p.Passed(next.Tick));
                    n=0;
                }
            }
            prior=next;
        }
    }
}
