using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using System.Diagnostics;

namespace AStudio;

// A single 100 × 100 local texture, reflected and sheared by AirDiagonal.
// The body carries the enamel highlight. Only the wake has vertical ribs.
internal static class AirTextureR5 {
    static readonly Geometry Shell=Geometry.Parse(
        "M0 23 Q0 19 3 18 L47 1 Q50 -0.2 53 1 L97 18 Q100 19 100 23 L100 61 Q100 64 97 63 L51 46 Q50 45.6 49 46 L3 63 Q0 64 0 61 Z");
    static readonly Geometry Leaf=Geometry.Parse(
        "M3.2 23.5 Q3.2 21.2 5.3 20.4 L48 4.2 Q50 3.4 52 4.2 L94.7 20.4 Q96.8 21.2 96.8 23.5 L96.8 56.6 Q96.8 59.3 94.4 58.4 L52 42.5 Q50 41.7 48 42.5 L5.6 58.4 Q3.2 59.3 3.2 56.6 Z");
    static readonly Geometry Ribs=MakeRibs();
    static Geometry MakeRibs(){
        var path=new StreamGeometry();
        using var c=path.Open();
        for(int i=0;i<10;i++){
            double x=i*5+1.1;
            c.BeginFigure(new Point(x,5),true);
            c.LineTo(new Point(x+2,5));c.LineTo(new Point(x+1.6,49));
            c.LineTo(new Point(x+.4,49));c.EndFigure(true);
        }
        return path;
    }
    static LinearGradientBrush Gradient(bool across,params (string Color,double Offset)[] stops){
        var b=new LinearGradientBrush{
            StartPoint=new RelativePoint(0,0,RelativeUnit.Relative),
            EndPoint=new RelativePoint(across?1:0,across?0:1,RelativeUnit.Relative)};
        foreach(var s in stops)b.GradientStops.Add(new GradientStop(Color.Parse(s.Color),s.Offset));
        return b;
    }
    static readonly IBrush Green=Gradient(true,("#04E407",0),("#06F604",.18),("#08FA02",.37),
        ("#28FF11",.5),("#08FA02",.63),("#06F604",.82),("#04E407",1));
    static readonly IBrush Pink=Gradient(true,("#E92078",0),("#FA3697",.18),("#FF42A7",.37),
        ("#FF6CC2",.5),("#FF42A7",.63),("#FA3697",.82),("#E92078",1));
    static readonly IBrush White=new SolidColorBrush(Colors.White);
    static readonly IBrush Wake=Gradient(false,("#FFFFFFFF",0),("#FFFFFFFF",.17),
        ("#D8FFFFFF",.33),("#80FFFFFF",.57),("#2AFFFFFF",.81),("#00FFFFFF",1));
    static readonly IBrush Filaments=Gradient(false,("#00FFFFFF",0),("#94FFFFFF",.32),
        ("#55FFFFFF",.58),("#00FFFFFF",1));
    // Fade at the sky edge for both directions. The Down transform mirrors
    // local Y, so its *entry* fades in, leaving the ground end crisp.
    static readonly IBrush UpExit=Gradient(false,("#00FFFFFF",0),("#FFFFFFFF",.145),("#FFFFFFFF",1));
    static readonly IBrush DownEntry=Gradient(false,("#FFFFFFFF",0),("#FFFFFFFF",.855),("#00FFFFFF",1));
    static readonly Rect Panel=new(0,0,100,100);

    static readonly Geometry Shade=Geometry.Parse("M0 20 L50 0 L100 20 L100 34 L50 14 L0 34 Z");
    static readonly Geometry Band=Geometry.Parse("M0 20 L50 0 L100 20 L100 29 L50 9 L0 29 Z");
    static readonly Geometry Rim=Geometry.Parse("M0 20 L50 0 L100 20 L100 22 L50 2 L0 22 Z");
    static readonly IBrush Tint=new SolidColorBrush(Color.Parse("#26083849"));
    static readonly IBrush Gloss=new SolidColorBrush(Color.Parse("#62FFFFFF"));
    static readonly IBrush Edge=new SolidColorBrush(Color.Parse("#8CFFFFFF"));
    static readonly Matrix StripeSpace=new(1,0,0,.94,0,3);

    static void Highlight(DrawingContext dc,double phase){
        using var mask=dc.PushGeometryClip(Leaf);
        using var texture=dc.PushTransform(StripeSpace);
        // The lower and upper limits lie outside the face. At the cycle
        // boundary the next band takes over at exactly the same location.
        for(int k=0;k<=2;k++){
            double y=(k-phase)*40;
            if(y < -16 || y > 48)continue;
            using var shift=dc.PushTransform(Matrix.CreateTranslation(0,y));
            dc.DrawGeometry(Tint,null,Shade);
            dc.DrawGeometry(Gloss,null,Band);
            dc.DrawGeometry(Edge,null,Rim);
        }
    }

    static void Face(DrawingContext dc,double width,bool up,double phase,double trail){
        // Give the mirrored halves a subpixel overlap at the centre so
        // separately antialiased edges cannot expose a hairline of road.
        double bleed=Math.Min(3,70/Math.Max(width,1));
        var half=new Rect(-bleed,0,50+bleed,50);
        for(int side=-1;side<=1;side+=2){
            using var m=dc.PushTransform(new Matrix(side,.37,0,trail,50,40));
            dc.DrawRectangle(Wake,null,half);
            if(width>=52)dc.DrawGeometry(Filaments,null,Ribs);
        }
        dc.DrawGeometry(White,null,Shell);
        dc.DrawGeometry(up?Green:Pink,null,Leaf);
        Highlight(dc,phase);
    }

    internal static void Edit(DrawingContext dc,double width,bool up,double? seconds){
        double phase=seconds is double time?AirFlow108.Step(time):.48;
        // Keep the projected hit region stationary. The full arrow floats
        // by just a few percent and the wake ends at the same anchor.
        double lift=seconds.HasValue?Math.Sin(phase*Math.Tau)*3.2:0;
        using var shift=dc.PushTransform(Matrix.CreateTranslation(0,-lift));
        Face(dc,width,up,phase,(41.5+lift)/50);
    }

    internal static void Play(DrawingContext dc,double width,bool up,bool inverted,double phase){
        using var clip=dc.PushClip(Panel);
        using var fade=dc.PushOpacityMask(up?UpExit:DownEntry,Panel);
        // The 100-unit panel can contain the previous wake and the next tip.
        // At phase wrap the two copies exchange roles at the same position.
        const double pitch=144;
        for(int k=0;k<=1;k++){
            double y=(k-phase)*pitch;
            if(y>=100||y<=-109)continue;
            using var move=dc.PushTransform(Matrix.CreateTranslation(0,y));
            Face(dc,width,up^inverted,phase,1);
        }
    }
}

internal sealed partial class PreviewSurface {
    readonly DispatcherTimer airTimerR5=new(){Interval=TimeSpan.FromMilliseconds(1000d/30)};
    int arrowCountR5;
    double textureTimeR5;

    bool animateInFocus=true;
    internal void AirWindowFocus(bool active){
        animateInFocus=active;
        if(!active)airTimerR5.Stop();
        else if(IsEffectivelyVisible)InvalidateVisual();
    }
    bool AnimateAirR5=>animateInFocus&&arrowCountR5!=0&&Air&&!HideSelection&&Data!=null&&
        IsEffectivelyVisible&&TopLevel.GetTopLevel(this) is Window{WindowState:not WindowState.Minimized};

    void InitAirR5(){
        airTimerR5.Tick+=(_,_)=>{
            if(!AnimateAirR5){airTimerR5.Stop();return;}
            InvalidateVisual();
        };
        DetachedFromVisualTree+=(_,_)=>airTimerR5.Stop();
    }
    void BeginAirR5(){
        arrowCountR5=0;
        // Playback must reproduce the same texture after a seek, redraw or
        // rate change. Read the frame's chart time once, before motion slices.
        textureTimeR5=HideSelection&&Data is {} scene
            ?scene.Timing.Seconds(ScrubTick??Tick)
            :Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
    }
    // Count actual draw calls, including arrows on imported, protected rows.
    // Holds, Actions and off-screen events alone do not run the timer.
    double? ArrowTimeR5(SightPlane p){
        if(!Air)return null;
        if(p.InPlayback)return textureTimeR5;
        arrowCountR5++;
        return textureTimeR5;
    }
    internal double? ArrowPreviewTime(SightPlane p)=>ArrowTimeR5(p);
    void FinishAirR5(){
        if(AnimateAirR5){
            if(!airTimerR5.IsEnabled)airTimerR5.Start();
        }else if(airTimerR5.IsEnabled)airTimerR5.Stop();
    }
}
