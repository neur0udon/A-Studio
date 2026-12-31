using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;

namespace AStudio;

internal sealed partial class PreviewSurface
{
    // Cache a fixed alphabet. Neither layout nor a growing cache of formatted
    // integers belongs on the frame clock. Width and height follow the track.
    static readonly IBrush Alloy=new ImmutableLinearGradientBrush(
        Ramp((0,"FFFFFF"),(.16,"F4F3EE"),(.41,"D4D3CB"),(.52,"BABAB2"),
             (.69,"D5D3CA"),(.86,"B6B6AB"),(1,"8B8A86")),
        startPoint:new RelativePoint(0,0,RelativeUnit.Relative),
        endPoint:new RelativePoint(0,1,RelativeUnit.Relative));
    static readonly Pen AlloyShadow=new(B("C3282232"),5.7,lineJoin:PenLineJoin.Round);
    static readonly Pen AlloyEdge=new(B("F5FFFEFD"),3.8,lineJoin:PenLineJoin.Round);
    static readonly Pen AlloyInset=new(B("9B595667"),1.45,lineJoin:PenLineJoin.Round);
    static readonly Geometry?[] alloyFaces=BuildFaces();
    static Geometry?[] BuildFaces(){
        const string alphabet="0123456789COMB";
        var result=new Geometry?[alphabet.Length];
        var face=new Typeface(new FontFamily("Arial"),FontStyle.Normal,FontWeight.Bold);
        for(int i=0;i<result.Length;i++){
            var letter=new FormattedText(alphabet[i].ToString(),CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,face,132,Brushes.White);
            result[i]=letter.BuildGeometry(default);
        }
        return result;
    }
    static void MetalGlyph(DrawingContext dc,int glyph,double axis,double offset,double center,
                           double width,double height,double slant){
        if(alloyFaces[glyph] is not {} shape)return;
        var b=shape.Bounds;
        if(b.Width<=0||b.Height<=0)return;
        double sx=width/b.Width,sy=height/b.Height,skew=slant*offset/b.Height;
        var matrix=new Matrix(sx,0,skew,sy,axis+offset-b.Center.X*sx-b.Center.Y*skew,center-b.Center.Y*sy);
        using(dc.PushTransform(matrix)){
            dc.DrawGeometry(null,AlloyShadow,shape);
            dc.DrawGeometry(null,AlloyEdge,shape);
            dc.DrawGeometry(Alloy,AlloyInset,shape);
        }
    }
    // Fit the raster to the actual output size. The title fits in one draw and
    // all positions reuse ten tiles. Resizing within a bucket costs no uploads.
    RenderTargetBitmap? comboSheet;
    int comboPitch,comboRow;
    void DropComboSheet(){comboSheet?.Dispose();comboSheet=null;}
    void PrepareCombo(SightPlane p){
        var scale=Avalonia.Controls.TopLevel.GetTopLevel(this)?.RenderScaling??1;
        double span=p.Across;
        double height=Math.Min(.08*p.Height,.077*span);
        int dx=(int)Math.Clamp(Math.Round(span*.172*scale/16),5,32)*16;
        int dy=(int)Math.Clamp(Math.Round(height*scale/8),4,28)*8;
        if(comboSheet!=null&&dx==comboPitch&&dy==comboRow)return;
        var sheet=new RenderTargetBitmap(new PixelSize(dx*5,dy*3),new Vector(96,96));
        try{
            using(var baked=sheet.CreateDrawingContext()){
                double reference=dx/.172;
                for(int i=0;i<10;i++){
                    double digitWidth=i switch{1=>.075,4=>.144,_=>.137};
                    MetalGlyph(baked,i,(i%5+.5)*dx,0,(i/5+.5)*dy,digitWidth*reference,dy*.825,0);
                }
                ReadOnlySpan<int> label=[10,11,12,13,11];
                ReadOnlySpan<double> xs=[-.124,-.063,.001,.064,.123];
                ReadOnlySpan<double> widths=[.053,.056,.059,.052,.056];
                for(int i=0;i<label.Length;i++)
                    MetalGlyph(baked,label[i],dx,xs[i]*reference,2.5*dy,widths[i]*reference,dy*.4875,.078);
            }
            DropComboSheet();
            comboSheet=sheet;
            comboPitch=dx;comboRow=dy;
        }catch{sheet.Dispose();throw;}
    }
    internal int ComboShown {get;private set;}
    void DrawCombo(DrawingContext dc,PerspectiveData data,SightPlane p){
        ComboShown=0;
        var pose=HideSelection?DigitPose:ComboPose.Rest;
        int count=data.Combo.At(p.Start);
        if(count<5)return;
        ComboShown=count;
        PrepareCombo(p);
        // Keep the counter behind the chart at the exact paused/scrubbed tick.
        // It stays still and dimmer while editing so thin paths remain legible.
        using var ink=dc.PushOpacity(Editing&&!HideSelection ? .62 : 1);
        using var atlasSampling=dc.PushRenderOptions(new RenderOptions{BitmapInterpolationMode=BitmapInterpolationMode.LowQuality});
        double axis=p.Width*.5,w=p.Across,h=p.Height;
        double cell=.172*w,row=Math.Min(.08*h,.077*w);
        int dx=comboPitch,dy=comboRow;
        dc.DrawImage(comboSheet!,new Rect(0,2*dy,dx*2,dy),new Rect(axis-cell,.476*h-row*.5,cell*2,row));
        Span<char> digits=stackalloc char[5];
        if(!count.TryFormat(digits,out int n,provider:CultureInfo.InvariantCulture))return;
        double stride=n switch{2=>.174,3=>.169,_=>.159};
        double run=cell*pose.Width,rise=row*pose.Height;
        double baseY=(.558-pose.Rise)*h;
        var rect=new Rect(-run*.5,-rise*.5,run,rise);
        for(int i=0;i<n;i++){
            int d=digits[i]-'0';
            double offset=(i-(n-1)*.5)*w*stride*pose.Space;
            var source=new Rect((d%5)*dx,(d/5)*dy,dx,dy);
            using(dc.PushTransform(new Matrix(1,0,.105*offset/(row*.825),1,axis+offset,baseY)))
                dc.DrawImage(comboSheet!,source,rect);
        }
    }
}
