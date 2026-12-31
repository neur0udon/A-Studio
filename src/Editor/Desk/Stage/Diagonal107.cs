using Avalonia;
using Avalonia.Media;

namespace AStudio;

// A short arrow has a single timing anchor. Both ends of the illustrated
// ribbon share its perspective scale. All hit tests use the same sheared quad.
internal readonly record struct AirDiagonal(double Axis,double Top,double Span,double Length,double Lean,bool Up){
    const double Shoulder=.19;
    internal Rect Bounds=>new(Axis+Math.Min(0,Lean)-Span*.5,Top,Span+Math.Abs(Lean),Length);

    internal Rect? CenterBand {get;init;}
    internal bool Inverted {get;init;}
    internal static bool Build(SightPlane p,double tick,double lane,double width,double z,int side,bool up,out AirDiagonal visual){
        visual=default;
        if(side is <0 or >2||z<=0||width<=0||!double.IsFinite(z+lane+width+tick))return false;
        var foot=p.Project(tick,lane+width*.5);
        var air=p.Project(tick,lane+width*.5,z);
        var projected=p.Project(tick,lane+width,z).X-p.Project(tick,lane,z).X;
        // The tail fades immediately above its ground key. Keep the point
        // on screen even at the outer lane of a tall, narrow viewport.
        var height=foot.Y-air.Y;
        var top=Math.Max(2,air.Y-.07*height);
        var length=foot.Y-.035*height-top;
        // A slim one-lane arrow and a wider fan on broad notes. The lateral
        // motion of a diagonal is a distance on the road, independent of Z.
        double coverage=.40+.10*Math.Clamp(width-1,0,3)+.014*Math.Max(0,width-4);
        var span=Math.Max(2,projected*coverage);
        if(length<2||span>=p.Width-4)return false;
        var x=Math.Clamp(foot.X,2+span*.5,p.Width-2-span*.5);
        double lean=(side-1)*(up?1:-1)*150*projected/(RoadCamera91.Lane*width);
        lean=Math.Clamp(lean,2+span*.5-x,p.Width-2-span*.5-x);
        visual=new(x,top,span,length,lean,up);
        // The original straight-arrow handles are at full lane width on
        // the air plane. Keep them as well as the new visible outline.
        if(side==1)visual=visual with{
            CenterBand=p.AirRect(foot.X-projected*.5,air.Y,projected,p.Scale(tick))};
        return true;
    }
    internal static bool Project(SightPlane p,string pen,PenNode n,out AirDiagonal result){
        result=default;
        return ArrowGlyph.Valid(pen)&&Build(p,n.Tick,n.LaneX,n.Width,8,ArrowGlyph.Side(pen),ArrowGlyph.Rise(pen),out result);
    }
    internal static bool Physical(SightPlane p,PerspectiveData data,M11.Node n,int index,out AirDiagonal visual){
        visual=default;
        if(n.Kind!=M11.Kind.Air||n.Role=="CC"||(uint)index>=(uint)data.Frame.Items.Length)return false;
        var key=data.ArrowDirectionR7(index);
        if(key==null||!Build(p,n.Tick,n.X,n.Width,n.Height,ArrowGlyph.Side(key),key is "UL" or "UC" or "UR",out visual))
            return false;
        visual=visual with{Inverted=data.ArrowInvertedR8(index)};
        return true;
    }

    // The projected tip is v=0 for either direction. A Down uses the same
    // coordinates reflected vertically, with its point near the ground.
    internal Point PointAt(double u,double v){
        double depth=Up?v:1-v;
        return new(Axis+Lean*(1-depth)+(u-.5)*Span,Top+depth*Length);
    }
    internal bool Hit(Point at,out int edge,out double distance){
        edge=0;
        distance=double.MaxValue;
        double depth=(at.Y-Top)/Length;
        double v=Up?depth:1-depth;
        if(CenterBand is {} old&&at.X>=old.Left&&at.X<old.Right&&at.Y>=old.Top&&at.Y<=old.Bottom){
            double grip=Math.Min(7,old.Width*.225);
            edge=at.X-old.Left<=grip?-1:old.Right-at.X<=grip?1:0;
            distance=Math.Abs(old.Center.Y-at.Y);
            if(edge==0&&v>=Shoulder&&v<=.965&&Math.Abs(at.X-Axis)<=Span*.5&&
                    Math.Abs(at.X-Axis)>=Span*.5-Math.Min(7,.225*Span))
                edge=at.X<Axis?-1:1;
            return true;
        }
        if(v<0||v>.965)return false;
        double offset=at.X-Axis-Lean*(1-depth);
        double half=.5*Span*Math.Min(1,v/Shoulder);
        if(Math.Abs(offset)>half)return false;
        double band=Math.Min(7,.225*Span);
        if(v>=Shoulder)edge=offset<band-half?-1:half-offset<=band?1:0;
        distance=Math.Abs(v-.325)*Length;
        return true;
    }
    internal bool Intersects(Rect box){
        if(CenterBand is {} old&&old.Intersects(box))return true;
        if(!Bounds.Intersects(box))return false;
        double a=(box.Top-Top)/Length,b=(box.Bottom-Top)/Length;
        if(!Up)(a,b)=(1-b,1-a);
        double from=Math.Max(0,a),to=Math.Min(.965,b);
        if(to<from)return false;
        // Horizontal extrema on this y interval occur at an end or shoulder.
        var first=PointAt(.5,from).X;
        var last=PointAt(.5,to).X;
        double r=.5*Span;
        double r0=r*Math.Min(1,from/Shoulder),r1=r*Math.Min(1,to/Shoulder);
        double left=Math.Min(first-r0,last-r1),right=Math.Max(first+r0,last+r1);
        if(from<Shoulder&&to>Shoulder){
            var shoulder=PointAt(.5,Shoulder).X;
            left=Math.Min(left,shoulder-r);
            right=Math.Max(right,shoulder+r);
        }
        return left<box.Right&&right>box.Left;
    }
    internal Matrix Transform {
        get {
            double sign=Up?1:-1;
            var origin=PointAt(0,0);
            return new Matrix(Span*.01,0,-sign*Lean*.01,sign*Length*.01,origin.X,origin.Y);
        }
    }
    static readonly Pen Focus=new(new SolidColorBrush(Color.Parse("#E7FBFF")),1.5);
    internal void Paint(DrawingContext dc,bool selected,double? seconds=null){
        using(dc.PushTransform(Transform))
            AirTextureR5.Edit(dc,Span,Up^Inverted,seconds);
        if(!selected)return;
        var a=PointAt(.5,0);var b=PointAt(1,Shoulder);var c=PointAt(1,.965);
        var d=PointAt(0,.965);var e=PointAt(0,Shoulder);
        dc.DrawLine(Focus,a,b);dc.DrawLine(Focus,b,c);dc.DrawLine(Focus,c,d);
        dc.DrawLine(Focus,d,e);dc.DrawLine(Focus,e,a);
        if(CenterBand is {} band){
            double h=Math.Min(5,band.Height*.23);
            foreach(double x in new[]{band.Left,band.Right})
                dc.DrawLine(Focus,new Point(x,band.Center.Y-h),new Point(x,band.Center.Y+h));
        }
    }
}
