using Avalonia.Media.TextFormatting;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using M11;

namespace AStudio;

internal readonly record struct Readout(int Objects,int Air,int Ribbons,int CoveredLines,int Marks,int Selected);
internal sealed partial class PreviewSurface:Control
{
    internal Action<DrawingContext,SightPlane>? Overlay,PointerGuides814;
    internal bool ShowLines=true,Editing,Assist,HideSelection;
    internal string? PlacementInfo;
    internal PerspectiveData? Data {get;set;}
    // Typed positions override the usual width preview's original fractional offset.
    internal double? WidthLeftR6;
    internal double WidthLaneR6(PerspectiveData data,int index,Shape shape)=>
        WidthLeftR6??data.PreviewLaneR6(index,shape.X,shape.Width);
    internal double Tick {get;set;}
    internal double? ScrubTick {get;set;}
    internal bool Air {get;set;}=true;
    internal Readout Stats {get;private set;}
    internal Action<PointerWheelEventArgs>? Scrolled;
    internal Action<double>? Pick;
    internal int SpeedSteps { get; set; }=36;
    internal double TravelSeconds=>PreviewTiming.Flight(SpeedSteps);
    internal double Range=>Data?.Timing.Travel(ScrubTick??Tick,TravelSeconds)??960*TravelSeconds;
    internal SightPlane Plane=>new(Bounds.Width,Bounds.Height,ScrubTick??Tick,Range){
        Clock=Data?.Timing,FlightSeconds=TravelSeconds,
        SkySpan=Math.Max(Data?.AirSpan108??8,EditSpan108),
        SkyBottom91=Math.Min(Data?.AirBottom91??0,PickingHeight?Math.Min(GridBase108,0):0),
        SkyTop=Math.Max(Data?.AirTop108??8,EditTop108)};
    internal PreviewSurface(){
        ClipToBounds=true;Focusable=true;InitAirR5();
        DetachedFromVisualTree+=(_,_)=>{ClearFloor();DropContours();DropLabels();DropComboSheet();light?.Dispose();light=null;};
        PointerWheelChanged+=(_,e)=>{
            if(!double.IsFinite(e.Delta.Y)||e.Delta.Y==0)return;
            e.Handled=true;Scrolled?.Invoke(e);
        };
        PointerPressed+=(_,e)=>{
            if(Editing||e.Handled)return;
            if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed||Data==null)return;
            Focus();var at=e.GetPosition(this);
            var p=Plane;
            double t=p.UnderPointer(at.Y);
            if(at.Y>=p.Horizon&&at.Y<=p.NearY&&at.X>=p.Project(t,0).X&&at.X<=p.Project(t,16).X){
                e.Handled=true;Pick?.Invoke(Math.Round(t,MidpointRounding.AwayFromZero));
            }
        };
    }
    static SolidColorBrush B(string hex)=>new(Color.Parse("#"+hex));
    static LinearGradientBrush Wash(string from,string to)=>new(){
        StartPoint=new RelativePoint(0,0,RelativeUnit.Relative),EndPoint=new RelativePoint(0,1,RelativeUnit.Relative),
        GradientStops=new GradientStops{new GradientStop(Color.Parse("#"+from),0),new GradientStop(Color.Parse("#"+to),1)}
    };
    static readonly LinearGradientBrush Back=Wash("132637","09111B"),LaneA=Wash("1F3446","16283C"),
        LaneB=Wash("253B51","1B3046"),EdgeShade=Wash("405C7B","202F42");
    static readonly SolidColorBrush White=B("F1FAFF"),Soft=B("A2BBD0"),Dark=B("091724"),Mint=B("66F3D7"),
        Coral=B("FF857F"),Gold=B("FFC260"),LightBlue=B("76D9FF"),Rose=B("FF9ACE"),Royal=B("C5AEFF"),
        Sea=B("89F9B4"),Pale=B("CDDAEE"),Highlight=B("99FFFFFF"),Panel=B("E6101D2A"),
        Fade=B("182D45"),Glow=B("2766F3D7"),Shadow=B("A0091522");
    static readonly Pen LaneLine=new(B("3C5268"),.7),Quarter=new(B("6F8699"),1.25),Mid=new(B("8CACC5"),1.5),
        FrameEdge=new(B("9FB8D1"),1.3),
        AirPath=new(B("8D90FFC1"),1.1),Outline=new(White,1.5),
        Judge=new(Mint,2),SoftJudge=new(B("4766F3D7"),9),CenterPath=new(B("E8FFFFFF"),1.75),
        Rim=new(B("517B9DB9"),1),DarkPen=new(Dark,1.2);
    static readonly Typeface TextType=new(EditorFonts.Family,FontStyle.Normal,FontWeight.SemiBold),
        CodeType=new(EditorFonts.Family,FontStyle.Normal,FontWeight.Bold);
    readonly Dictionary<(string,double,IBrush,Typeface),TextLayout> labels=[];
    void DropLabels(){
        foreach(var item in labels.Values)item.Dispose();
        labels.Clear();
    }
    readonly List<SpanNote> ribbons=[];
    readonly List<Rect> notes=[];
    static readonly Dictionary<IBrush,Pen> inkPens=new();
    static Pen Edge(IBrush c){
        if(!inkPens.TryGetValue(c,out var pen))inkPens.Add(c,pen=new(c,1.5));
        return pen;
    }
    static void Box(DrawingContext g,IBrush? fill,IPen? pen,double x,double y,double w,double h,double round=0){
        if(w<=0||h<=0)return;
        g.DrawRectangle(fill,pen,new Rect(x,y,w,h),round,round);
    }
    TextLayout Label(string text,double size,IBrush brush,bool mono)=>
        PanelText(text,size,brush,mono?CodeType:TextType);
    // A FormattedText retains the source, but DrawText still reshapes it on
    // each pass. Draw each cached layout before requesting another one.
    internal TextLayout PanelText(string text,double size,IBrush brush,Typeface face,double room=0){
        var key=(text,size,brush,face);
        if(!labels.TryGetValue(key,out var label)){
            if(labels.Count>=768)DropLabels();
            label=new TextLayout(text,face,size,brush);
            labels.Add(key,label);
        }
        if(room>0&&label.Width>room)return PanelText(text,size*room/label.Width,brush,face);
        return label;
    }
    void Print(DrawingContext g,string text,double x,double y,double size,IBrush brush,bool mono=true,double room=240){
        var label=Label(text,size,brush,mono);
        if(label.Width<=room)label.Draw(g,new Point(x-label.Width*.5,y-label.Height*.5));
    }
    static void Band(DrawingContext g,IBrush fill,Point a,Point b,Point c,Point d)=>
        g.DrawGeometry(fill,null,Quad(a,b,c,d));
    internal static StreamGeometry Quad(Point a,Point b,Point c,Point d){
        var geometry=new StreamGeometry();
        using(var path=geometry.Open()){
            path.BeginFigure(a,true);
            path.LineTo(b);path.LineTo(c);path.LineTo(d);path.EndFigure(true);
        }
        return geometry;
    }
    static SolidColorBrush NoteColor(Node n)=>n.Kind switch{
        Kind.Tap=>BForTap,Kind.ExTap=>Gold,Kind.Flick=>Mint,Kind.Damage=>Coral,
        Kind.Hold=>Gold,Kind.Slide=>LightBlue,Kind.Air=>Sea,Kind.AirSlide=>Royal,Kind.Crush=>Rose,_=>Pale
    };
    static readonly SolidColorBrush BForTap=B("FD7299");
    // This is the same projection used by hits. The rails continue below the
    // judgement line, while editing and timing still end exactly at the line.
    static readonly IBrush StudioBackdrop=Wash("172335","0B121D");
    static readonly IBrush SidePanel=Wash("19273A","101B2A");
    static readonly IBrush SideFold=Wash("162234","0D1826");
    static readonly IBrush TrackBlack=Wash("030407","070608");
    static readonly IBrush Rail=Wash("503B22","856036");
    static readonly IBrush RailRim=Wash("77592F","A57841");
    static readonly IBrush Seam=Wash("251F1B","67523C");
    static readonly IBrush MidSeam=Wash("362F28","906C4C");
    static readonly IBrush Grade=B("7A684B");
    static readonly IBrush GoldMark=B("FFD785");
    static readonly IBrush JudgeCore=B("FFFCE6");
    static readonly IBrush JudgeEdge=B("EAC36A");
    static readonly IBrush JudgeSoft=B("78462E08");
    static readonly IBrush JudgeShade=B("34462E08");
    static readonly Pen LabelLine=new(B("394655"),1);
    internal int Groups {get;private set;}=8;
    internal int SeparatorCount=>Groups-1;
    internal void ConfigureDividers(int count){
        if(count is not(2 or 4 or 8 or 16 or 32))throw new ArgumentOutOfRangeException(nameof(count));
        if(Groups==count)return;
        Groups=count;
        ClearFloor();InvalidateVisual();
    }
    sealed class TrackMesh {
        internal readonly Size Size;
        internal readonly double Across,JudgeY;
        internal readonly int Count;
        internal readonly List<(IBrush Brush,StreamGeometry Shape)> Panels=[];
        internal TrackMesh(SightPlane p,int count){
            Size=new(p.Width,p.Height);Across=p.Across;JudgeY=p.NearY;Count=count;
            double h=p.Height,w=p.Width,near=p.NearY,far=p.Horizon;
            double z=RoadCamera91.Scale(1);
            double lower=1+(1-z)*(h-near)/(near-far);
            double edge=p.Across/2,side=Math.Clamp(p.Across*RoadCamera91.Side/(16*RoadCamera91.Lane),3,w*.062);
            double stroke=Math.Clamp(p.Across*.00185,.85,2.8);
            double mid=w*.5;
            void Strip(IBrush color,double x1,double x2){
                Panels.Add((color,Quad(new(mid+x1*lower,h),new(mid+x2*lower,h),
                         new(mid+x2*z,far),new(mid+x1*z,far))));
            }
            // Continue the side folds into the space above the vanishing edge.
            // Floor edges and side rails share a vanishing point with the lane marks.
            double Top(double top,double bottom)=>mid+top-(bottom-top)*far/(h-far);
            // Non-emissive geometry. No illuminated side rails, no moving lamps.
            foreach(int sign in new[]{-1,1}){
                double outer=sign*(edge+side);
                Panels.Add((SidePanel,Quad(new(mid+sign*mid,h),new(mid+outer*lower,h),
                    new(Top(outer*z,outer*lower),0),new(mid+sign*mid,0))));
                Panels.Add((SideFold,Quad(new(mid+sign*mid,h),new(mid+sign*w*.405,h),
                    new(Top(sign*w*.15,sign*w*.405),0),new(Top(sign*w*.19,sign*mid),0))));
                Strip(Rail,sign*edge,outer);
                Strip(RailRim,sign*edge,sign*(edge+stroke*1.4));
            }
            Strip(TrackBlack,-edge,edge);
            for(int i=1;i<=count;i++){
                double x=-edge+p.Across*i/(count+1);
                bool center=i*2==count+1;
                double half=stroke*(center?.80:.60);
                Strip(center?MidSeam:Seam,x-half,x+half);
            }
            // Only the horizontal judgement line is illuminated.
            void Beam(IBrush color,double radius){
                double da=(1-z)*radius/(near-far),l=edge*(1+da),r=edge*(1-da);
                Panels.Add((color,Quad(new(mid-l,near+radius),new(mid+l,near+radius),
                    new(mid+r,near-radius),new(mid-r,near-radius))));
            }
            double band=JudgeRadius110(h);
            Beam(JudgeShade,band*4.4);
            Beam(JudgeSoft,band*3.1);
            Beam(JudgeEdge,band*1.55);
            Beam(JudgeCore,band);
        }
    }
    TrackMesh? floor;
    void ClearFloor()=>floor=null;
    void PaintFloor(DrawingContext g,SightPlane p){
        var size=new Size(p.Width,p.Height);
        if(floor==null||floor.Size!=size||floor.Across!=p.Across||floor.JudgeY!=p.NearY||floor.Count!=SeparatorCount)floor=new TrackMesh(p,SeparatorCount);
        Box(g,StudioBackdrop,null,0,0,p.Width,p.Height);
        foreach(var item in floor.Panels)g.DrawGeometry(item.Brush,null,item.Shape);
        if(!Editing||HideSelection&&!ShowLines)return;
        // Lane coordinates remain stable for all display presets.
        if(p.Height>=330){
            for(int k=0;k<16;k++){
                if(p.Across<405&&k%2!=0)continue;
                Print(g,k.ToString("D2"),p.Project(p.Start,k+.5).X,p.NearY+(p.Height-p.NearY)*.61,
                      11,k%4==0?GoldMark:Soft);
            }
        }
    }
    void PaintTempoR6(DrawingContext g,PerspectiveData data,SightPlane p){
        var tempo=Label(data.Timing.Bpm(p.Start)+data.NoteScroll813?.Caption(p.Start),p.Width<720?12:p.Width>=1800?18:15,GoldMark,true);
        var inset=Math.Clamp(p.Width*.02,12,32);
        tempo.Draw(g,new Point(Math.Max(0,p.Width-inset-tempo.Width),Math.Clamp(p.Horizon*.18,10,22)));
    }
    BeatGrid? lineGrid;
    int lineParts,cacheSpeed;
    double lineLength,lineHeight,lineStart,lineEnd;
    GridMark[] lines=[];
    ReadOnlySpan<GridMark> Lines(PerspectiveData data,SightPlane p){
        int parts=ShowLines?data.Divisions:1;
        double height=p.NearY-p.Horizon;
        if(data.Grid!=lineGrid||parts!=lineParts||SpeedSteps!=cacheSpeed||height!=lineHeight||
           p.Range<lineLength*.85||p.Range>lineLength*1.15||
           p.Start<lineStart||p.Far>lineEnd){
            lineGrid=data.Grid;lineParts=parts;lineHeight=height;lineLength=p.Range;cacheSpeed=SpeedSteps;
            lineStart=Math.Max(0,p.Start-p.Range*.25);
            lineEnd=Math.Min(DeskMotion.Limit,p.Far+p.Range*1.5);
            // Sample the densest part of the projected field at the near edge.
            // Let the projected spacing below thin the horizon, not the entire chart.
            lines=data.Grid.Lines(lineStart,lineEnd,RoadCamera91.Stretch*height*((lineEnd-lineStart)/p.Range),parts).ToArray();
        }
        int lo=0,hi=lines.Length;
        while(lo<hi){
            int mid=(lo+hi)>>1;
            if(lines[mid].Tick<p.Start)lo=mid+1;else hi=mid;
        }
        return lines.AsSpan(lo);
    }
    static readonly Pen AirGuideBase=new(B("2550FB87"),5);
    static readonly Pen AirGuideCore=new(B("EA71FF98"),1.45);
    static void Guide(DrawingContext g,SightPlane p){
        var center=p.Project(p.Start,8,8);
        var a=new Point(0,center.Y);var b=new Point(p.Width,center.Y);
        g.DrawLine(AirGuideBase,a,b);
        g.DrawLine(AirGuideCore,a,b);
    }
    int DrawRoad(DrawingContext g,PerspectiveData data,SightPlane p){
        double now=p.Start;
        var a=p.Project(now,0);var b=p.Project(now,16);
        PaintFloor(g,p);
        int drawn=DrawArcadeGrid110(g,data,p);
        if(Assist&&data.PinnedLane is {} lane&&data.PinnedTick is {} pin&&pin>=now&&pin<=p.Far){
            var l=p.Project(pin,lane);var r=p.Project(pin,lane+1);
            Box(g,Glow,Edge(Mint),l.X,l.Y-5,r.X-l.X,10,2);
        }

        return drawn;
    }
    readonly record struct PathPoint(double Tick,double X,double Width,double Height){
        internal static PathPoint Of(Node n)=>new(n.Tick,n.X,n.Width,n.Elevated?n.Height:0);
        internal static PathPoint Mix(PathPoint a,PathPoint b,double t)=>
            new(a.Tick+(b.Tick-a.Tick)*t,a.X+(b.X-a.X)*t,
                a.Width+(b.Width-a.Width)*t,a.Height+(b.Height-a.Height)*t);
        internal static PathPoint Sample(SpanNote path,double t){
            var start=Of(path.Start);var end=Of(path.End);
            if(path.Controls.Length==0)return Mix(start,end,t);
            int count=path.Controls.Length+2;
            if(count>34)return Mix(start,end,t);
            Span<PathPoint> work=stackalloc PathPoint[count];
            work[0]=start;work[^1]=end;
            for(int i=1;i<count-1;i++)work[i]=Of(path.Controls[i-1]);
            for(int n=count-1;n>0;n--)for(int i=0;i<n;i++)work[i]=Mix(work[i],work[i+1],t);
            return work[0];
        }
        internal PathPoint Clip(PathPoint other,SightPlane p){
            if(Tick==other.Tick||Tick>=p.PaintStart&&Tick<=p.Far)return this;
            double target=Math.Clamp(Tick,p.PaintStart,p.Far);
            return Mix(this,other,(target-Tick)/(other.Tick-Tick)) with{Tick=target};
        }
    }
    static readonly Dictionary<IBrush,IBrush> ribbonsByColor=new();
    static IBrush Film(SolidColorBrush brush){
        if(!ribbonsByColor.TryGetValue(brush,out var fill)){
            var c=brush.Color;fill=new SolidColorBrush(Color.FromArgb(95,c.R,c.G,c.B));ribbonsByColor.Add(brush,fill);
        }
        return fill;
    }
    // Depth and width use the same camera as the hit tester. We construct a
    // closed silhouette instead of painting adjacent quads (dark cracks at joins).
    readonly record struct RailPoint(double L,double R,double Y,double Z){
        internal Point At(double v){
            double feather=Math.Min((R-L)*.055,19*Z);
            return new(v<.5?L+feather*(v*2):R-feather*((1-v)*2),Y);
        }
        internal Point Stripe(double s)=>new((L+R)*.5+s*Math.Min((R-L)*.14,4.45*Z),Y);
    }
    // Paused AIR animation and mouse motion often repeat the entire ground.
    // Reuse only matching paint slots from the previous stationary frame.
    // Compare every sample, including the interior of a curve. Never keep a
    // chart, an edit history or an unbounded sequence of camera positions.
    readonly record struct ContourSlot(RailPoint[] Trace,double First,double Last,bool Stripe,StreamGeometry Mesh);
    readonly List<ContourSlot> contours=[];
    double previousStart=double.NaN;
    int nextContour,contourBudget;
    void DropContours(){
        contours.Clear();previousStart=double.NaN;nextContour=contourBudget=0;
    }
    void BeginContours(SightPlane p){
        nextContour=0;
        contourBudget=!HideSelection&&p.Start==previousStart?24576:0;
        previousStart=HideSelection?double.NaN:p.Start;
        if(contourBudget==0)contours.Clear();
    }
    void EndContours(){
        if(nextContour<contours.Count)contours.RemoveRange(nextContour,contours.Count-nextContour);
        contourBudget=0;
    }
    StreamGeometry RibbonContour(ReadOnlySpan<RailPoint> trace,double first,double last,bool stripe=false){
        if(contourBudget<trace.Length||nextContour>=768)return MakeContour(trace,first,last,stripe);
        contourBudget-=trace.Length;
        int index=nextContour++;
        if(index<contours.Count){
            var old=contours[index];
            if(first==old.First&&last==old.Last&&stripe==old.Stripe&&trace.SequenceEqual(old.Trace))return old.Mesh;
        }
        var shape=MakeContour(trace,first,last,stripe);
        var slot=new ContourSlot(trace.ToArray(),first,last,stripe,shape);
        if(index==contours.Count)contours.Add(slot);else contours[index]=slot;
        return shape;
    }
    static StreamGeometry MakeContour(ReadOnlySpan<RailPoint> trace,double first,double last,bool stripe){
        static Point PointAt(RailPoint r,double k,bool stripe)=>stripe?r.Stripe(k):r.At(k);
        var mesh=new StreamGeometry();
        using(var pen=mesh.Open()){
            pen.BeginFigure(PointAt(trace[0],first,stripe),true);
            for(int i=1;i<trace.Length;i++)pen.LineTo(PointAt(trace[i],first,stripe));
            for(int i=trace.Length-1;i>=0;i--)pen.LineTo(PointAt(trace[i],last,stripe));
            pen.EndFigure(true);
        }
        return mesh;
    }
    void RibbonDividers(DrawingContext g,SightPlane p,ReadOnlySpan<RailPoint> trace,StreamGeometry shell,bool hold){
        // At any sample the projected spacing is Across * Z / Groups.
        // Between samples both the shell edges and the grid are straight.
        // Include all intermediate extrema and an AA margin on both sides.
        double center=p.Width*.5,min=Groups,max=0;
        foreach(var sample in trace){
            double inv=Groups/(p.Across*sample.Z);
            min=Math.Min(min,(sample.L-center-2)*inv+Groups*.5);
            max=Math.Max(max,(sample.R-center+2)*inv+Groups*.5);
        }
        int first=Math.Max(1,(int)Math.Ceiling(min)),last=Math.Min(Groups-1,(int)Math.Floor(max));
        if(first>last)return;
        var a=trace[0];var b=trace[^1];
        using(g.PushGeometryClip(shell)){
            for(int k=first;k<=last;k++){
                double dx=(k-Groups*.5)*p.Across/Groups;
                g.DrawLine(hold?AcrossHold:AcrossSlide,new(center+dx*a.Z,a.Y),new(center+dx*b.Z,b.Y));
            }
        }
    }
    // The global palette must not retain per-frame brushes through mutable
    // collection notifications. Only immutable values are shared across paints.
    static ImmutableGradientStop[] Ramp(params (double offset,string ink)[] colors)=>
        colors.Select(c=>new ImmutableGradientStop(c.offset,Color.Parse("#"+c.ink))).ToArray();
    // The ramp runs from the physical head to the tail, including the hidden
    // part outside the viewport. Passing the line cannot create a second head.
    static readonly ImmutableGradientStop[] HoldFull=Ramp((0,"FC97CC"),(.12,"B04EA2"),(.28,"EA9042"),
        (.49,"FEBC08"),(.66,"FFD105"),(.82,"FFA31E"),(.95,"F96883"),(1,"F59EB7"));
    static readonly ImmutableGradientStop[] HoldStart=Ramp((0,"FB9FDF"),(.14,"AE4C9E"),(.32,"ED9740"),(.65,"FFC518"),(1,"FFBF0F"));
    static readonly ImmutableGradientStop[] HoldEnd=Ramp((0,"FFBF0F"),(.62,"FFD010"),(.86,"FF9D23"),(1,"F66A9B"));
    static readonly ImmutableGradientStop[] SlideStart=Ramp((0,"FFFDF3"),(.033,"FFBBEF"),(.12,"EC49B2"),
        (.31,"B570C5"),(.56,"6CA5DD"),(.80,"21CEEF"),(1,"00E5FF"));
    static readonly IBrush HoldMid=B("FFBF0F"),SlideMid=B("00E5FF"),SlideHalo=B("524AF8FF"),
        SlideCore=B("F400EBFF"),SlideShine=B("9BBDFFFF");
    static readonly Pen AcrossHold=new(B("B1FFF1B2"),.92),AcrossSlide=new(B("A8CEF3FF"),.86);
    static readonly ImmutableGradientStop[] Intersection=Ramp((0,"FFFFF9FF"),(.12,"F0FFE1FA"),
        (.38,"F1FFFF73"),(.74,"EDFFFF36"),(1,"DAFFF779"));
    static IBrush RibbonInk(SightPlane p,SpanNote span,bool hold){
        bool head=span.Start.Role=="BG",tail=span.End.Role is "EN" or "EX";
        if(!head&&(!hold||!tail))return hold?HoldMid:SlideMid;
        return Coat(p,span.Start.Tick,span.End.Tick,
            hold?(head?(tail?HoldFull:HoldStart):HoldEnd):SlideStart);
    }
    static IBrush Coat(SightPlane p,double from,double to,ImmutableGradientStop[] stops){
        if(p.Motion813 is {} motion){
            var (a,b)=Ramp813(p,from,to);
            if(b-a<1e-6)return new SolidColorBrush(stops[a>.5?stops.Length-1:0].Color);
            double step=1/(b-a);
            double y0=1+a*step,y1=(b-1)*step;
            if(motion.Velocity<0){y0=1-y0;y1=1-y1;}
            return new ImmutableLinearGradientBrush(stops,startPoint:new RelativePoint(0,y0,RelativeUnit.Relative),
                endPoint:new RelativePoint(0,y1,RelativeUnit.Relative));
        }
        double origin=p.Depth(from),length=p.Depth(to)-origin;
        double Progress(double tick){
            double v=Math.Clamp((p.Depth(tick)-origin)/length,0,1);
            double q=RoadCamera91.Perspective*length;
            return (1+q)*v/(1+q*v);
        }
        double start=Progress(p.PaintStart),end=Progress(p.Far);
        if(end-start<1e-6)return new SolidColorBrush(stops[start>.5?stops.Length-1:0].Color);
        double scale=1/(end-start);
        return new ImmutableLinearGradientBrush(stops,
            startPoint:new RelativePoint(0,1+start*scale,RelativeUnit.Relative),
            endPoint:new RelativePoint(0,(end-1)*scale,RelativeUnit.Relative));
    }
    // The interval tree returns segments in time order. For straight, integral
    // HOLDs a 16-entry sweep is enough even for a dense stack of identical notes.
    // A lane covered until tick t is free at t. Never brighten touching edges.
    readonly double[] coveredUntil=new double[16];
    int brightAreas;
    void HighlightCrossings(DrawingContext g,SightPlane p,int x,int width,double from,double until){
        int stop=x+width;
        double near=Math.Max(p.PaintStart,from);
        for(int lane=x;lane<stop;){
            int next=lane+1;
            double to=Math.Min(coveredUntil[lane],until);
            while(next<stop&&Math.Min(coveredUntil[next],until)==to)next++;
            double far=Math.Min(to,p.Far);
            if(near<far){
                Band(g,Coat(p,from,to,Intersection),p.Project(near,lane),p.Project(near,next),
                     p.Project(far,next),p.Project(far,lane));
                brightAreas++;
            }
            for(;lane<next;lane++)coveredUntil[lane]=Math.Max(coveredUntil[lane],until);
        }
    }
    // A width change or explicit control is rare. Clip the real projected
    // silhouettes instead of approximating them with lane rectangles.
    readonly record struct HoldPaint(double End,double Left,double Right,StreamGeometry Mesh);
    readonly List<HoldPaint> goldBodies=[];
    bool complexHolds;
    void HighlightShape(DrawingContext g,SightPlane p,SpanNote span,StreamGeometry mesh){
        double l=Math.Min(span.Start.X,span.End.X);
        double r=Math.Max(span.Start.X+span.Start.Width,span.End.X+span.End.Width);
        foreach(var point in span.Controls){l=Math.Min(l,point.X);r=Math.Max(r,point.X+point.Width);}
        HighlightMask(g,p,span.Min,span.Max,l,r,mesh);
    }
    void HighlightMask(DrawingContext g,SightPlane p,double from,double until,double l,double r,StreamGeometry mesh){
        for(int i=goldBodies.Count-1;i>=0;i--){
            var other=goldBodies[i];
            if(other.End<=from){goldBodies.RemoveAt(i);continue;}
            if(l>=other.Right||r<=other.Left)continue;
            double to=Math.Min(until,other.End);
            if(Math.Max(from,p.PaintStart)>=Math.Min(to,p.Far))continue;
            double top=p.Project(Math.Min(to,p.Far),0).Y,bottom=p.Project(Math.Max(from,p.PaintStart),0).Y;
            using(g.PushGeometryClip(other.Mesh))
            using(g.PushGeometryClip(mesh))
                Box(g,Coat(p,from,to,Intersection),null,0,Math.Min(top,bottom),p.Width,Math.Abs(bottom-top));
            brightAreas++;
        }
        goldBodies.Add(new(until,l,r,mesh));
    }
    void GroundLayer(DrawingContext g,SightPlane p,PerspectiveData data,ref int paths){
        int native=0;
        // Both lists are in start order. Walk each once to account for all three
        // combinations (original/original, working/working and mixed) in one sweep.
        Array.Fill(coveredUntil,double.NegativeInfinity);
        goldBodies.Clear();brightAreas=0;tracesDrawn=0;BeginStrips();
        // Switching to geometric intersection must happen before painting
        // the first native or project strip, so mixed overlaps are included.
        complexHolds=data.FractionalHoldsR6||
            WidthPath110 is {Pen:"hold"} preview&&preview.Nodes[0].LaneX!=preview.Nodes[0].X;
        foreach(var s in ribbons){
            if(s.Start.Kind!=Kind.Hold)continue;
            if(s.Controls.Length!=0||s.Start.X!=s.End.X||s.Start.Width!=s.End.Width||
               s.Start.X!=MathF.Truncate(s.Start.X)||s.Start.Width!=MathF.Truncate(s.Start.Width)||
               s.Start.X<0||s.Start.X+s.Start.Width>16){complexHolds=true;break;}
        }
        foreach(var v in onStage815){
            if(v.Pen!="hold"||v.Last<=p.PaintStart||v.First>=p.Far)continue;
            while(native<ribbons.Count&&ribbons[native].Min<=v.First){
                var original=ribbons[native++];
                if(original.Start.Kind==Kind.Hold)PaintGround(g,p,original);
            }
            PathSection(g,p,v,1,Editing&&!HideSelection&&Marked.Contains(v.Id),true);
            paths++;
        }
        while(native<ribbons.Count){
            var original=ribbons[native++];
            if(original.Start.Kind==Kind.Hold)PaintGround(g,p,original);
        }
        goldBodies.Clear();
        foreach(var path in ribbons)if(path.Start.Kind==Kind.Slide)PaintGround(g,p,path);
    }
    int tracesDrawn;
    internal int AirJoins815 {get;private set;}
    internal int FrozenGuides815 {get;private set;}
    void DrawFrozenGuide815(DrawingContext g,ReadOnlySpan<RailPoint> rail){
        // Zero scroll collapses the body to a line, not its lateral motion.
        // Include intermediate extrema of spline and overshooting easings.
        double left=double.PositiveInfinity,right=double.NegativeInfinity;
        foreach(var r in rail){
            double x=(r.L+r.R)*.5;
            left=Math.Min(left,x);right=Math.Max(right,x);
        }
        if(right-left<.12)return;
        double y=rail[0].Y,h=Math.Clamp(rail[0].Z*2.75,1.25,3.6);
        Box(g,SlideHalo,null,left-h*.48,y-h,right-left+h,h*2,h);
        Box(g,SlideCore,null,left,y-h*.5,right-left,h,h*.5);
        Box(g,SlideShine,null,left,y-h*.32,right-left,h*.26);
        FrozenGuides815++;
    }
    void PaintGround(DrawingContext g,SightPlane p,SpanNote span){
        double start=span.Start.Tick,end=span.End.Tick;
        if(end<=start||span.Controls.Length>32){DrawRibbon(g,p,span);return;}
        double last=start;
        foreach(var node in span.Controls){
            if(node.Tick<last||node.Tick>end){DrawRibbon(g,p,span);return;}
            last=node.Tick;
        }
        double near=Math.Max(start,p.PaintStart),far=Math.Min(end,p.Far);
        if(far<=near)return;
        bool hold=span.Start.Kind==Kind.Hold;
        int parts=span.Controls.Length==0&&p.Clock?.Crosses(near,far)!=true?1:(int)Math.Clamp(
            Math.Abs(p.Project(near,8).Y-p.Project(far,8).Y)/5,18,72);
        Span<RailPoint> temp=stackalloc RailPoint[74];
        int count=0;
        static RailPoint SampleAt(SightPlane p,PathPoint n){
            var a=p.Project(n.Tick,n.X);
            var b=p.Project(n.Tick,n.X+n.Width);
            return new(a.X,b.X,a.Y,p.Scale(n.Tick));
        }
        var a=PathPoint.Of(span.Start);
        for(int i=1;i<=parts;i++){
            var b=PathPoint.Sample(span,i/(double)parts);
            if(b.Tick>near&&a.Tick<far){
                if(count==0)temp[count++]=SampleAt(p,a.Clip(b,p));
                temp[count++]=SampleAt(p,b.Clip(a,p));
            }
            a=b;
        }
        if(count<2)return;
        var trace=temp[..count];
        if(p.Motion813 is {Velocity:0}){
            if(!hold&&!span.Hidden)DrawFrozenGuide815(g,trace);
            return;
        }
        if(p.Motion813 is {Velocity:<0})trace.Reverse();
        if(trace[0].Y-trace[^1].Y<.12)return;
        var shape=RibbonContour(trace,0,1);
        var feather=RibbonContour(trace,.17,.83);
        var inner=RibbonContour(trace,.46,.54);
        bool head=span.Start.Role=="BG",tail=span.End.Role is "EN" or "EX";
        if(!hold&&Data!=null&&Data.NativeRamps815.TryGetValue(span,out var ramp)){
            head=true;
            start=ramp.Start;
            end=ramp.End;
        }
        int material=hold?(head?(tail?0:1):tail?2:3):(head?4:5);
        TintStrip(g,p,start,end,trace,material,shape,feather,inner);
        if(hold){
            if(complexHolds)HighlightShape(g,p,span,shape);
            else HighlightCrossings(g,p,(int)span.Start.X,(int)span.Start.Width,span.Min,span.Max);
        }
        RibbonDividers(g,p,trace,shape,hold);
        bool guide=!hold&&!span.Hidden;
        if(guide)tracesDrawn++;
        RecordStrip(trace,shape,feather,inner,hold,Guid.Empty,guide,false);
    }
    static int RibbonParts(SightPlane p,SpanNote span)=>
        span.Controls.Length==0&&p.Clock?.Crosses(span.Min,span.Max)!=true?1:(int)Math.Clamp((span.Max-span.Min)/p.Range*p.Height/5,12,56);
    void DrawRibbon(DrawingContext g,SightPlane p,SpanNote span,int tint=0){
        if(span.Start.Kind is Kind.Crush or Kind.AirSlide){PaintNativeAir815(g,p,span,tint);return;}
        var color=NoteColor(span.Start);
        var pen=Edge(color);
        int parts=RibbonParts(p,span);
        var prior=PathPoint.Of(span.Start);
        for(int i=1;i<=parts;i++){
            var next=PathPoint.Sample(span,i/(double)parts);
            if(!p.Passed(Math.Max(prior.Tick,next.Tick))&&Math.Min(prior.Tick,next.Tick)<=p.Far){
                var first=prior.Clip(next,p);var last=next.Clip(prior,p);
                var a=p.Project(first.Tick,first.X,first.Height);
                var b=p.Project(first.Tick,first.X+first.Width,first.Height);
                var c=p.Project(last.Tick,last.X+last.Width,last.Height);
                var d=p.Project(last.Tick,last.X,last.Height);
                Band(g,Film(color),a,b,c,d);
                g.DrawLine(pen,a,d);g.DrawLine(pen,b,c);
                if(!span.Hidden)g.DrawLine(CenterPath,new((a.X+b.X)*.5,a.Y),new((c.X+d.X)*.5,c.Y));
            }
            prior=next;
        }
    }
    // Paint the existing A Studio cap once in its own 2D coordinates. A
    // projective transform moves both edges along their respective lanes.
    // The timing anchor (y=0) is fixed, including on a reverse scroll slice.
    static bool GroundFace91(DrawingContext g,SightPlane p,Rect box,string? family,int width,
        double scale,bool selected){
        if(!(box.Width>0&&box.Height>0&&scale>0))return false;
        var face=box;
        var transform=p.FaceTransform91(scale,ref face);
        using(g.PushTransform(transform)){
            double shade=Math.Clamp(face.Height*.065,.45,2.5);
            Box(g,Shadow,null,face.Left,face.Top+shade,face.Width,face.Height+shade*.5,2);
            SeparateGrid(g,p,face);
            bool painted=NoteSkin.Paint(g,family,width,face);
            if(selected)g.DrawRectangle(null,Outline,face.Inflate(1.5),3,3);
            return painted;
        }
    }
    static readonly IBrush DistantRim=B("EE06090F");
    static void SeparateGrid(DrawingContext g,SightPlane p,Rect face){
        if(p.PlaybackGrid&&face.Height<=12)
            g.DrawRectangle(DistantRim,null,face.Inflate(1),2,2);
    }
    void DrawNote(DrawingContext g,PerspectiveData data,SightPlane p,Node n,int index,bool chosen){
        if(n.Kind==Kind.AirSlide&&n.Role is "BG" or "LC" or "EX"){
            if(n.Role=="LC"&&Editing&&!HideSelection)
                g.DrawEllipse(LineBright,null,p.Project(n.Tick,n.X+n.Width*.5,n.Height),2.8,2.8);
            return;
        }
        double lane110=n.Kind==Kind.Air?data.LaneXR6(index):n.X;
        if(WidthNote110 is {} w110&&w110.Index==index){
            lane110=WidthLaneR6(data,index,w110.Shape);
            n=n with{X=(float)lane110,Width=w110.Shape.Width};
        }
        float span110=n.Width;
        var color=NoteColor(n);
        double air=n.Elevated?n.Height:0;
        var start=p.Project(n.Tick,lane110,air);var end=p.Project(n.Tick,lane110+span110,air);
        double w=end.X-start.X,x=start.X,mid=x+w*.5,y=start.Y;
        double scale=p.Scale(n.Tick);
        if(w<=0||!double.IsFinite(y))return;
        if(n.Role=="CC"){
            if(Editing&&!HideSelection)Box(g,White,chosen?Outline:DarkPen,mid-3,y-3,6,6,2);
            return;
        }
        bool airTail=Air&&data.Combo.NativeAirTail814(index);
        if(n.Kind==Kind.Slide&&n.Role=="EX"&&!airTail){
            if(chosen)g.DrawEllipse(null,Outline,new Point(mid,y),4,4);
            return;
        }
        string raw=(uint)index<(uint)data.Frame.Items.Length?data.Frame.Items[index].Kind:"";
        raw=PhysicalSkin.Direction(data.Frame,index,raw);
        Variant? variant=data.Variants.TryGetValue(index,out var editable)?editable:null;
        bool locked=variant==null;
        int span=span110 is >=1 and <=16&&span110==MathF.Truncate(span110)?(int)span110:0;
        var family=airTail?"ahtapend":NoteSkin.Family(variant,raw,n);
        double dx=Math.Min(w*.08,1.5),l=x+dx,width=w-2*dx;
        if(n.Elevated){
            var foot=p.Project(n.Tick,lane110+span110*.5);
            if(AirDiagonal.Physical(p,data,n,index,out var diagonal)){
                if(p.Passed(n.Tick))return;
                var seconds=ArrowTimeR5(p);
                if(p.InPlayback)AirFlow108.Projected(p,diagonal,seconds).Paint(g);
                else diagonal.Paint(g,chosen,seconds);
                if(data.VisibleAirLink913((long)n.Tick,lane110,span110))
                    JoinedArrow109(g,p,diagonal,new Point(mid,y),n.Tick);
                if(!p.InPlayback&&locked&&Assist)NoteSkin.Lock(g,diagonal.Bounds);
                return;
            }
            var center=new Point(mid,y-p.AirHeight(scale));
            var airBox=n.Kind==Kind.Air?p.AirRect(l,y,width,scale):new Rect(l,center.Y,width,y-center.Y);
            bool textured=n.Kind==Kind.AirSlide?PaintActionFace815(g,airBox,span,family):
                n.Kind!=Kind.Air&&NoteSkin.Paint(g,family,span,airBox);
            if(!textured&&n.Kind==Kind.Crush){
                PaintCrush(g,airBox);textured=true;
            }
            if(!textured){
                // No observed direction or no matching texture.
                // Show a neutral outline without inventing an upwards arrow.
                Box(g,Panel,Edge(color),l,airBox.Y,width,airBox.Height,2);
            }
            if(locked&&Assist){
                if(textured)if(n.Kind!=Kind.Air)Box(g,NoteSkin.Shade,null,l,airBox.Y,width,airBox.Height,2);
                NoteSkin.Lock(g,airBox);
            }
            if(chosen)Box(g,null,Outline,l-1.5,airBox.Y-1.5,width+3,airBox.Height+3,2.5);

            return;
        }
        double h=p.GroundHeight(scale);
        var body=new Rect(l,y-h*.5,width,h);
        bool skinned=GroundFace91(g,p,body,family,span,scale,chosen);
        if(!skinned){
            Box(g,color,DarkPen,l,y-h*.5,width,h,2);
            Box(g,Highlight,null,l+1.5,y-h*.5+1,width-3,1.3,1);
        }
        if(locked&&Assist){
            Box(g,NoteSkin.Shade,null,l,body.Y,width,h,2);
            NoteSkin.Lock(g,body);
        }
        if(!Assist&&!chosen||h<8&&!chosen)return;
        string title=n.Kind switch{
            Kind.Tap=>"TAP",Kind.ExTap=>"EX",Kind.Flick=>"FLICK",Kind.Damage=>"DMG",
            Kind.Hold=>"HOLD",Kind.Slide=>n.Role is "ST" or "LC"?n.Role:"SLIDE",_=>n.Role
        };
        if(variant is {} v){
            var info=ShortCodes.Get(v);
            if(info.Type is 2 or 3)title=width>58?title+" "+info.Dir:info.Dir;
        }
        double font=h>=12?10:8,room=font*.63*title.Length+5;
        double left=l+(locked?14:2);
        if(left+room<=body.Right-1){
            Box(g,NoteSkin.Badge,null,left,y-Math.Min(h,font+2)*.5,room,Math.Min(h,font+2),2);
            Print(g,title,left+room*.5,y,font,White,true,room-1);
        }
    }
    // Seeking and pressing Q can land in the same UI pass. Do the cold work
    // before starting the audio clock even when the paused frame never painted.
    // This is only a prefetch. Render always queries the actual frame bounds.
    internal void PreparePlayback(double position,double rate){
        if(Data is not {} data||Bounds.Width<300||Bounds.Height<160)return;
        var p=Plane with{Start=position,Range=data.Timing.Travel(position,TravelSeconds),InPlayback=true};
        if(Editing&&ShowLines)Lines(data,p);
        WarmRamps();
        if(data.Combo.At(p.Far)>=5)PrepareCombo(p);
    }
    readonly List<SightPlane> notePlanes813=new();
    public override void Render(DrawingContext g){
        base.Render(g);
        BeginAirR5();
        if(Data is not {} data||Bounds.Width<300||Bounds.Height<160){DropContours();FinishAirR5();return;}
        var p=Plane;
        BeginContours(p);
        using var clip=g.PushClip(new Rect(Bounds.Size));
        notes.Clear();
        SectionTick110=null;SectionCount110=SectionLines110=0;SectionBounds110=default;
        int marks=DrawRoad(g,data,p);
        PointerGuides814?.Invoke(g,p);
        DrawHoldGrid110(g,p);
        if(Air)Guide(g,p);
        WarmRamps();
        DrawCombo(g,data,p);
        var editPlane=p;
        if(HideSelection)p=p with{InPlayback=true,PlaybackGrid=Editing&&ShowLines};
        int visible=0,air=0,paths=0,masked=0,selected=0;
        AirJoins815=FrozenGuides815=0;
        CrushFaces815=0;
        FirstCrush815=long.MaxValue;
        if(p.InPlayback&&data.NoteScroll813 is {Normal:false} motion){
            motion.Project(p,data.Last,notePlanes813);
            BudgetCrush815(data,p,notePlanes813);
            // Paint the furthest times first. All slices share a single playhead,
            // a single hit clock and the ordinary, forward-only editing grid.
            for(int i=notePlanes813.Count-1;i>=0;i--){
                SliceCrush815(i);
                DrawNoteFrame813(g,data,notePlanes813[i],ref visible,ref air,ref paths,ref masked,ref selected);
            }
            notePlanes813.Clear();
        }else{
            BudgetCrush815(data,p,null);
            DrawNoteFrame813(g,data,p,ref visible,ref air,ref paths,ref masked,ref selected);
        }
        Stats=new(visible,air,paths,masked,marks,selected);
        PaintTempoR6(g,data,p);
        if(!HideSelection&&!Assist&&visible==0&&paths==0&&!Air&&data.AirCount>0){
            double cx=p.Width*.5,cy=p.NearY*.55;
            Box(g,Panel,Rim,cx-134,cy-18,268,36,8);
            Print(g,"此段没有地面物件，可开启 AIR",cx,cy,14,White,false,262);
        }
        Overlay?.Invoke(g,editPlane);
        EndContours();
        FinishAirR5();
    }
    void DrawNoteFrame813(DrawingContext g,PerspectiveData data,SightPlane p,ref int visible,ref int air,
                          ref int paths,ref int masked,ref int selected){
        ribbons.Clear();
        PickPaths815(data,p);
        data.Chart?.Query(p.PaintStart,p.Far,ribbons);
        GroundLayer(g,p,data,ref paths);
        int first=data.Chart?.First(p.PaintStart)??0,end=data.Chart?.First(Math.BitIncrement(p.Far))??0;
        PlanSlideFaces(data,p,first,end);
        DrawPaths(g,data,p,false,ref visible,ref air,ref paths,ref selected);
        if(data.Chart is {} chart){
            bool Joined(int index,Node n)=>n.Kind==Kind.Air&&n.Role!="CC"&&
                data.VisibleAirLink913((long)n.Tick,data.LaneXR6(index),n.Width);
            // Put attached arrows below the elevated rail. An opaque tip must
            // not mask the join even when the animation reaches its peak.
            if(Air&&data.HasAirLinks913)for(int j=end-1;j>=first;j--){
                int index=data.ByTime[j];
                var n=chart.Physical[index];
                if(!Joined(index,n)||p.Passed(n.Tick))continue;
                DrawNote(g,data,p,data.VisibleNodeR6(index),index,Editing&&!HideSelection&&data.Selected.Contains(index));
            }
            foreach(var path in ribbons){
                if(!Air&&(path.Start.Elevated||path.End.Elevated))continue;
                if(path.Start.Kind==Kind.Crush){
                    int tint=data.CrushSpansR8.TryGetValue(path,out var crush)?crush.Tint:path.Start.Tint;
                    if(tint==35&&(p.InPlayback||!Editing))continue;
                    DrawRibbon(g,p,path,tint);
                }else if(path.Start.Kind is not (Kind.Hold or Kind.Slide))DrawRibbon(g,p,path);
                paths++;if(path.Hidden)masked++;
            }
            for(int layer=0;layer<(Air?2:1);layer++){
                if(layer==1&&data.CrushSpansR8.Count!=0){
                    foreach(var path in ribbons)if(path.Start.Kind==Kind.Crush&&data.CrushSpansR8.TryGetValue(path,out var crush)){
                        int hits=PaintNativeCrushR8(g,p,path,crush.Clock);
                        visible+=hits;air+=hits;
                    }
                }
                for(int j=end-1;j>=first;j--){
                    int index=data.ByTime[j];
                    if(chart.Physical[index].Elevated!=(layer==1))continue;
                    var note=data.VisibleNodeR6(index);
                    if(p.Passed(note.Tick))continue;
                    bool isSelected=Editing&&!HideSelection&&data.Selected.Contains(index);
                    if(note.Kind==Kind.Crush&&data.CrushRowsR8.Contains(index)){
                        if(Editing&&!p.InPlayback)
                            PaintCrushHandleR8(g,p.Project(note.Tick,note.X+note.Width*.5,note.Height),isSelected);
                        if(isSelected)selected++;
                        continue;
                    }
                    if(!Joined(index,note)&&(layer!=0||!PaintStackSlot(g,p,new(Guid.Empty,index))))
                        DrawNote(g,data,p,note,index,isSelected);
                    if(isSelected)selected++;
                    visible++;if(note.Elevated)air++;
                }
            }
        }
        faceAt.Clear();
        DrawPaths(g,data,p,true,ref visible,ref air,ref paths,ref selected);
    }
}
