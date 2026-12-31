using Avalonia.Media;
namespace AStudio;

// One chart clock drives both directions. Down travels with the highway,
// so the face takes longer to cross the panel than an ascending arrow.
internal readonly record struct AirFlow108(
    double Center,double Floor,double Span,double Rise,double Lean,bool Up,double Phase) {
    internal bool Inverted{get;init;}
    const double UpPeriod=.45,DownPeriod=1.05;
    static double PlaybackPhase(double seconds,bool up){
        double period=up?UpPeriod:DownPeriod;
        double fraction=(seconds%period)/period;
        return fraction<0?fraction+1:fraction;
    }
    // Paused editing has a stationary grip and its own small highlight motion.
    internal static double Step(double seconds){
        double cycles=seconds*2.5;
        return cycles-Math.Floor(cycles);
    }
    internal static AirFlow108 Project(SightPlane p,double tick,double x,double width,double z,int side,bool up,double? seconds=null){
        if(!AirDiagonal.Build(p,tick,x,width,z,side,up,out var shape))return default;
        return Projected(p,shape,seconds);
    }
    internal static AirFlow108 Projected(SightPlane p,AirDiagonal shape,double? seconds)=>
        new AirFlow108(shape.Axis,shape.Top+shape.Length,shape.Span,shape.Length,shape.Lean,shape.Up,
            PlaybackPhase(seconds??p.Clock?.Seconds(p.Start)??0,shape.Up)){Inverted=shape.Inverted};
    internal void Paint(DrawingContext g){
        if(Rise<=1||Span<=0)return;
        var shape=new AirDiagonal(Center,Floor-Rise,Span,Rise,Lean,Up);
        using var surface=g.PushTransform(shape.Transform);
        AirTextureR5.Play(g,Span,Up,Inverted,Phase);
    }
}
