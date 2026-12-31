using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;

namespace AStudio;
internal sealed partial class PreviewSurface
{
    // Render source ramps once. Every overlapping strip contributes its
    // own light, including over a combo glyph or a third simultaneous strip.
    const int RampHeight=1536,Pitch107=16;
    RenderTargetBitmap? light;
    static readonly RenderOptions Plus107=new(){BitmapBlendingMode=BitmapBlendingMode.Plus,
        BitmapInterpolationMode=BitmapInterpolationMode.LowQuality};

    void WarmRamps(){
        if(light!=null)return;
        var db=new RenderTargetBitmap(new PixelSize(Pitch107*18,RampHeight),new Vector(96,96));
        try{
            using var dc=db.CreateDrawingContext();
            static IBrush Coat107(ImmutableGradientStop[] stops)=>new ImmutableLinearGradientBrush(
                stops,startPoint:new RelativePoint(0,1,RelativeUnit.Relative),
                endPoint:new RelativePoint(0,0,RelativeUnit.Relative));
            IBrush[] ramp=[Coat107(HoldFull),Coat107(HoldStart),Coat107(HoldEnd),HoldMid,Coat107(SlideStart),SlideMid];
            ReadOnlySpan<double> weights=[.22,.36,.39];
            for(int col=0;col<ramp.Length;col++){
                for(int j=0;j<3;j++){
                    using(dc.PushOpacity(weights[j]))
                        dc.DrawRectangle(ramp[col],null,new Rect((col*3+j)*Pitch107,0,Pitch107,RampHeight));
                }
            }
            light=db;
        }catch{db.Dispose();throw;}
    }
    // The texture belongs to the complete note, not to a visible slice.
    // Use chart-time progress to keep both sides of a reversal in the same tint.
    static (double Start,double End) Ramp813(SightPlane p,double from,double until){
        if(until<=from)return (0,0);
        double q=RoadCamera91.Perspective*(until-from)/p.Range;
        double Progress(double at){
            double v=Math.Clamp((at-from)/(until-from),0,1);
            return RoadCamera91.Progress(v,q);
        }
        return (Progress(p.PaintStart),Progress(p.Far));
    }
    void TintStrip(DrawingContext dc,SightPlane plane,double from,double until,
        ReadOnlySpan<RailPoint> track,int type,Geometry outer,Geometry edge,Geometry inner){
        double left=track[0].L,right=track[0].R;
        foreach(var t in track){
            left=Math.Min(left,t.L);right=Math.Max(right,t.R);
        }
        double top=track[^1].Y,bottom=track[0].Y;
        if(bottom<=top||right<=left)return;
        // Use precisely the same section of the gradient at both clip planes.
        double start=plane.Depth(from),length=plane.Depth(until)-start;
        double Gradient(double u){
            if(length<1e-12)return 0;
            double v=Math.Clamp((u-start)/length,0,1);
            return 1-RoadCamera91.Progress(v,RoadCamera91.Perspective*length);
        }
        double y0=Gradient(1)*(RampHeight-1);
        double y1=Gradient(plane.Depth(plane.PaintStart))*(RampHeight-1);
        if(plane.Motion813!=null){
            var ramp=Ramp813(plane,from,until);
            y0=(1-ramp.End)*(RampHeight-1);
            y1=(1-ramp.Start)*(RampHeight-1);
        }
        if(type==4){
            double a=plane.Project(Math.Max(plane.PaintStart,from),8).Y;
            double b=plane.Project(Math.Min(plane.Far,until),8).Y;
            top=Math.Min(a,b);
            bottom=Math.Max(a,b);
        }
        // Keep the coverage mask exact. Rasterising the bitmap edge on that
        // same boundary would apply anti-aliasing twice at a shared vertex.
        var target=new Rect(left-1,top-1,right-left+2,bottom-top+2);
        void Band107(Geometry mask,int layer){
            var src=new Rect((3*type+layer)*Pitch107+4,y0,8,Math.Max(1,y1-y0));
            using var clip=dc.PushGeometryClip(mask);
            if(plane.Motion813 is {Velocity:<0}){
                using var flip=dc.PushTransform(new Matrix(1,0,0,-1,0,top+bottom));
                dc.DrawImage(light!,src,target);
            }else dc.DrawImage(light!,src,target);
        }
        using(dc.PushRenderOptions(Plus107)){
            Band107(outer,0);
            Band107(edge,1);
            Band107(inner,2);
        }
    }
}
