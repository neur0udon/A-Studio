using Avalonia;
using Avalonia.Media;
using System.Runtime.InteropServices;
namespace AStudio;

internal sealed partial class PreviewSurface {
    // Reuse the existing, clipped rail samples and three of the already
    // rendered feather contours. These are ground strips only, never ghosts.
    readonly record struct GroundStrip(int Offset,int Count,double Top,double Bottom,double Left,double Right,
        StreamGeometry Shell,StreamGeometry Feather,StreamGeometry Core,Guid Owner,bool Guide,bool Selected,bool Double);
    static readonly IBrush SelectedSlideWash81=new SolidColorBrush(Color.FromArgb(106,6,18,35));
    readonly List<GroundStrip> slides107=[],holds107=[];
    readonly Dictionary<(bool hold,RailPoint first,RailPoint last,int count),int> coincident107=[];
    RailPoint[] rails107=new RailPoint[128];
    int railEnd107,slidePairs107,mixedPairs107,guideCount107,nativeMix107;

    void BeginStrips(){
        holds107.Clear();slides107.Clear();coincident107.Clear();
        railEnd107=slidePairs107=mixedPairs107=guideCount107=nativeMix107=0;
    }
    void RecordStrip(ReadOnlySpan<RailPoint> rail,StreamGeometry shell,StreamGeometry feather,StreamGeometry core,
        bool hold,Guid owner,bool guide,bool selected){
        if(rail.Length<2||rail[0].Y-rail[^1].Y<.001)return;
        var list=hold?holds107:slides107;
        var key=(hold,rail[0],rail[^1],rail.Length);
        if(coincident107.TryGetValue(key,out var index)){
            var old=list[index];
            // Identical stacked strips need just one saturated composite. The
            // point-by-point check distinguishes curves with shared endpoints.
            if(rail.SequenceEqual(rails107.AsSpan(old.Offset,old.Count))){
                list[index]=old with{Double=true,Selected=old.Selected||selected,Guide=old.Guide||guide};
                if(!hold&&(old.Owner==Guid.Empty)!=(owner==Guid.Empty))nativeMix107++;
                return;
            }
        }
        coincident107[key]=list.Count;
        int offset=railEnd107;
        railEnd107+=rail.Length;
        if(railEnd107>rails107.Length)Array.Resize(ref rails107,Math.Max(railEnd107,rails107.Length*2));
        rail.CopyTo(rails107.AsSpan(offset));
        double left=rail[0].L,right=rail[0].R;
        foreach(var r in rail){left=Math.Min(left,r.L);right=Math.Max(right,r.R);}
        list.Add(new(offset,rail.Length,rail[^1].Y,rail[0].Y,left,right,shell,feather,core,owner,guide,selected,false));
    }

    // Test the same piecewise-linear edges used by RibbonContour. Within a
    // shared Y interval each edge is linear, so a crossing can happen even
    // when the two strips are disjoint at BOTH of the interval's endpoints.
    bool StripsOverlap(in GroundStrip a,in GroundStrip b){
        if(a.Left>=b.Right||a.Right<=b.Left||a.Top>=b.Bottom||a.Bottom<=b.Top||
           a.Owner!=Guid.Empty&&a.Owner==b.Owner)return false;
        static (double L,double R) At(RailPoint p,RailPoint q,double y){
            double t=(p.Y-y)/(p.Y-q.Y);
            return (p.L+t*(q.L-p.L),p.R+t*(q.R-p.R));
        }
        static bool Positive(double start,double end,ref double lo,ref double hi){
            // Exclude touching, collinear edges. Tolerance is in screen DIPs.
            const double epsilon=.001;
            if(start<=epsilon&&end<=epsilon)return false;
            if(start<=epsilon)lo=Math.Max(lo,(epsilon-start)/(end-start));
            if(end<=epsilon)hi=Math.Min(hi,(start-epsilon)/(start-end));
            return hi>lo;
        }
        int i=a.Offset,j=b.Offset;
        while(i+1<a.Offset+a.Count&&j+1<b.Offset+b.Count){
            var x=rails107[i];var y=rails107[i+1];
            var u=rails107[j];var v=rails107[j+1];
            double bottom=Math.Min(x.Y,u.Y),top=Math.Max(y.Y,v.Y);
            if(bottom-top>.001){
                var x0=At(x,y,bottom);var x1=At(x,y,top);
                var u0=At(u,v,bottom);var u1=At(u,v,top);
                double lo=0,hi=1;
                if(Positive(x0.R-u0.L,x1.R-u1.L,ref lo,ref hi)&&
                   Positive(u0.R-x0.L,u1.R-x1.L,ref lo,ref hi))return true;
            }
            if(y.Y>=v.Y)i++;
            if(v.Y>=y.Y)j++;
        }
        return false;
    }
    static readonly IBrush CrossEdge=B("0BFFE8FE"),CrossSoft=B("2CFFE7F9"),CrossWhite=B("68FFFFFF"),
        WarmEdge=B("0CFFED35"),WarmSoft=B("18FFFF74"),WarmWhite=B("3EFFFFEE"),
        GuideRim=B("691578A7");
    static void LightOverlap(DrawingContext g,in GroundStrip a,in GroundStrip b,bool warm){
        // Preserve the ordinary ramp and edge feather outside the true intersection.
        using(g.PushGeometryClip(a.Shell))g.DrawGeometry(warm?WarmEdge:CrossEdge,null,b.Shell);
        using(g.PushGeometryClip(a.Feather))g.DrawGeometry(warm?WarmSoft:CrossSoft,null,b.Feather);
        using(g.PushGeometryClip(a.Core))g.DrawGeometry(warm?WarmWhite:CrossWhite,null,b.Core);
    }
    void FinishStrips(DrawingContext g){
        if(slides107.Count!=0){
            if(slides107.Count>1)slides107.Sort(static (a,b)=>a.Top.CompareTo(b.Top));
            if(holds107.Count>1)holds107.Sort(static (a,b)=>a.Top.CompareTo(b.Top));
            var slides=CollectionsMarshal.AsSpan(slides107);
            var holds=CollectionsMarshal.AsSpan(holds107);
            int first=0;
            // Warm pairs first. A crossing of two Slides stays white when a
            // Hold passes beneath both. No Hold/Hold pairs enter this loop.
            foreach(ref readonly var s in slides){
                while(first<holds.Length&&holds[first].Bottom<=s.Top)first++;
                for(int j=first;j<holds.Length&&holds[j].Top<s.Bottom;j++){
                    ref readonly var h=ref holds[j];
                    if(!StripsOverlap(s,h))continue;
                    LightOverlap(g,s,h,true);mixedPairs107++;
                }
            }
            for(int i=0;i<slides.Length;i++){
                ref readonly var s=ref slides[i];
                if(s.Double){LightOverlap(g,s,s,false);slidePairs107++;}
                for(int j=i+1;j<slides.Length&&slides[j].Top<s.Bottom;j++){
                    ref readonly var other=ref slides[j];
                    if(!StripsOverlap(s,other))continue;
                    LightOverlap(g,s,other,false);slidePairs107++;
                    if((s.Owner==Guid.Empty)!=(other.Owner==Guid.Empty))nativeMix107++;
                }
            }
            // All guide strokes must remain above the final mixed bodies.
            // The darker rim also keeps cyan legible on a plain cyan Slide.
            foreach(ref readonly var s in slides){
                if(!s.Guide)continue;
                var rail=rails107.AsSpan(s.Offset,s.Count);
                g.DrawGeometry(GuideRim,null,RibbonContour(rail,-1.48,1.48,true));
                g.DrawGeometry(SlideCore,null,RibbonContour(rail,-1,1,true));
                g.DrawGeometry(SlideShine,null,RibbonContour(rail,-.86,-.54,true));
                guideCount107++;
            }
        }
        foreach(var h in holds107)if(h.Selected)g.DrawGeometry(null,MarkedTrace,h.Shell);
        foreach(var s in slides107)if(s.Selected)g.DrawGeometry(SelectedSlideWash81,MarkedTrace,s.Shell);
        slides107.Clear();holds107.Clear();coincident107.Clear();
    }
}
