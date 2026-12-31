using Avalonia;
using System.Globalization;
using M11;
namespace AStudio;

// Offline timing uses only the tempo events. Keep the chart offset and all
// source records untouched. Missing tempo is reported on the transport.
internal sealed class PreviewTiming
{
    readonly double[] ticks,seconds,rates;
    readonly bool[] estimated;
    internal PreviewTiming(Timing time){
        var marks=new List<(double Tick,double Rate,bool Assumed)>{(0,120,true)};
        foreach(var m in time.Tempos){
            if(m.Tick<0||m.Tick>DeskMotion.Limit)continue;
            if(m.Tick==0)marks[0]=(0,m.Value,false);
            else if(marks[^1].Assumed||m.Value!=marks[^1].Rate)marks.Add((m.Tick,m.Value,false));
        }
        ticks=new double[marks.Count];seconds=new double[marks.Count];rates=new double[marks.Count];estimated=new bool[marks.Count];
        for(int i=0;i<marks.Count;i++){
            (ticks[i],rates[i],estimated[i])=marks[i];
            if(i>0)seconds[i]=seconds[i-1]+(ticks[i]-ticks[i-1])/(rates[i-1]*8);
            if(!double.IsFinite(seconds[i])||i>0&&seconds[i]<=seconds[i-1]||
               !double.IsFinite(rates[i]*8)||rates[i]<=0||!double.IsFinite(DeskMotion.Limit/(rates[i]*8)))
                throw new InvalidDataException("速度事件超出预览时钟的可表示范围。");
        }
    }
    static int At(double[] values,double value){
        int index=Array.BinarySearch(values,value);
        return Math.Max(0,index>=0?index:~index-1);
    }
    internal double Seconds(double tick){
        int index=At(ticks,tick);
        return seconds[index]+(tick-ticks[index])/(rates[index]*8);
    }
    internal double Tick(double time){
        int index=At(seconds,time);
        return ticks[index]+(time-seconds[index])*(rates[index]*8);
    }
    internal double ShiftTick(double tick,double deltaSeconds){
        if(deltaSeconds==0)return tick;
        int i=At(ticks,tick);
        // Avoid a round trip through absolute seconds for same-tempo shifts.
        // That loss of precision can turn e.g. 468.5 ticks into 468.49999999999994.
        double target=tick+deltaSeconds*(rates[i]*8);
        if((i==0||target>=ticks[i])&&(i+1==ticks.Length||target<=ticks[i+1]))return target;
        return Tick(Seconds(tick)+deltaSeconds);
    }
    // The visible wall and the note motion share one field length.
    // Scroll affects only this visible window, never song duration or beat spacing.
    internal static double Flight(int quarters){
        double speed=Math.Clamp(quarters,1,60)*.25;
        double above=Math.Max(0,speed-10);
        return (7*RoadCamera91.Visible)/(above>0?10+above*above:speed);
    }
    internal double Travel(double start,double duration){
        int i=At(ticks,start);
        double delta=duration*(rates[i]*8);
        if(i+1<ticks.Length&&delta>ticks[i+1]-start)
            delta=Tick(Seconds(start)+duration)-start;
        return Math.Clamp(delta,.000001,DeskMotion.Limit);
    }
    internal bool Crosses(double a,double b)=>At(ticks,a)!=At(ticks,b);
    internal double Elapsed(double start,double end){
        int i=At(ticks,start);
        if(end>=ticks[i]&&(i+1==ticks.Length||end<=ticks[i+1]))
            return (end-start)/(rates[i]*8);
        return Seconds(end)-Seconds(start);
    }
    internal double RateAt(double tick)=>rates[At(ticks,tick)];
    internal long LastRateTick815(long tick){
        int next=At(ticks,tick)+1;
        return next<ticks.Length?(long)Math.Ceiling(ticks[next])-1:long.MaxValue;
    }
    internal string Bpm(double tick){
        int index=At(ticks,tick);
        return (estimated[index]?"估算 ":"")+"BPM "+rates[index].ToString("G10",CultureInfo.InvariantCulture);
    }
}

internal sealed partial class PerspectiveData
{
    internal readonly Frame Frame;
    internal readonly Chart? Chart;
    internal readonly HashSet<int>? NativeAirHolds;
    internal Timing Time{get;private set;}
    internal PreviewTiming Timing{get;private set;}
    internal BeatGrid Grid{get;private set;}
    readonly Timing nativeTime81;
    readonly BeatGrid nativeGrid81;
    readonly NoteScroll813? nativeScroll813;
    internal NoteScroll813? NoteScroll813{get;private set;}
    internal void UseTiming81(Timing? edited,NoteScroll813? motion){
        var clock=edited??nativeTime81;
        NoteScroll813=edited==null?nativeScroll813:motion;
        if(ReferenceEquals(Time,clock))return;
        var preview=new PreviewTiming(clock);
        Grid=edited==null?nativeGrid81:new BeatGrid(clock);
        Time=clock;Timing=preview;
        UpdateTimingExtent81();
    }
    internal readonly Dictionary<int,Variant> Variants=new();
    internal readonly HashSet<int> Selected;
    internal int Divisions;
    internal readonly int[] ByTime;
    // Native requests still carry integer lane anchors. Project the same
    // fractional offset on the destination until it reaches the road edge.
    internal double PreviewLaneR6(int index,int anchor,int width){
        double source=LaneXR6(index);
        if(laneOffsetsR6.TryGetValue(index,out var style)&&style.Units is <0 or >=1_000_000)
            return anchor+style.Units/1_000_000d;
        return Math.Clamp(Math.Round(anchor+(source-Math.Floor(source)),6),0,16-width);
    }
    internal bool FractionalHoldsR6 {get;private set;}
    internal long Last {get;private set;}
    readonly long nativeLast;
    readonly double nativeEnd;
    internal InkPath[] Paths {get;private set;}=[];
    internal long[] ExtraTicks {get;private set;}=[];
    internal int[] ExtraCounts {get;private set;}=[];
    internal double DraftEnd {get;set;}
    internal readonly double Original;
    internal readonly double InitialRange;
    internal readonly int AirCount;
    internal readonly string Track;
    internal readonly int? PinnedLane;
    internal readonly long? PinnedTick;
    double authoredEnd81;
    // A source can have distant dormant signatures (even thousands of bars
    // past the music). Only new event positions extend the editable timeline.
    // The two maps are sorted, so scan their common suffix once per edit.
    void UpdateTimingExtent81(){
        authoredEnd81=0;
        if(ReferenceEquals(Time,nativeTime81))return;
        int old=nativeTime81.Tempos.Length-1;
        for(int i=Time.Tempos.Length-1;i>=0;i--){
            long t=Time.Tempos[i].Tick;
            while(old>=0&&nativeTime81.Tempos[old].Tick>t)old--;
            if(old>=0&&nativeTime81.Tempos[old].Tick==t)continue;
            authoredEnd81=t;break;
        }
        old=nativeTime81.Measures.Length-1;
        for(int i=Time.Measures.Length-1;i>=0;i--){
            var m=Time.Measures[i];
            while(old>=0&&nativeTime81.Measures[old].Bar>m.Bar)old--;
            if(old>=0&&nativeTime81.Measures[old].Bar==m.Bar)continue;
            authoredEnd81=Math.Max(authoredEnd81,m.Tick);break;
        }
    }
    internal double EndTick=>Math.Min(DeskMotion.Limit,Math.Max(DraftEnd,Math.Max(nativeEnd,Math.Max(Last,authoredEnd81)+960d)));
    internal PerspectiveData(DeskSession session){
        var doc=session.Doc;
        Frame=doc.View;
        PhysicalSkin.For(doc,Frame);
        var raw=doc.Snapshot(Frame.Key);
        if(LabFiles.Digest(raw)!=Frame.Key.Hash)throw new InvalidDataException("当前谱面的预览摘要不一致。");
        Grid=new BeatGrid(doc);
        if(Frame.Items.IsEmpty){
            Time=BlankSeed.TryRead(raw,out _,out _)?new Timing([new Meter(0,4,4)],[new Tempo(0,120)]):doc.SourceTiming81;
            ByTime=[];
        }else{
            Chart=M11.Chart.Parse(raw);
            NativeAirHolds=MargreteBinary.Preview(raw,Chart);
            ReadCrushR8(Chart);
            IndexSlides815(Chart);
            Time=Chart.Time;
            if(Chart.Info.Hash!=Frame.Key.Hash||Chart.Physical.Length!=Frame.Items.Length)
                throw new InvalidDataException("当前谱面的物理记录数或预览摘要不一致。");
            ByTime=Enumerable.Range(0,Chart.Physical.Length).OrderBy(i=>Chart.Physical[i].Tick).ToArray();
            foreach(var i in ByTime){
                var note=Chart.Physical[i];
                var row=Frame.Items[i];
                if(note.Tick!=row.Tick||note.X!=row.X||note.Width!=row.Width||row.Index!=i)
                    throw new InvalidDataException("预览中的物件与原始位置不一致。");
                if(note.Elevated)AirCount++;
                if(row.Reference is {} r)Variants.Add(i,r.Short.Kind);
                Last=Math.Max(Last,row.Tick);
            }
        }
        nativeScroll813=AStudio.NoteScroll813.Read(raw,Time);
        if(nativeScroll813 is {} native){
            // Keep TIL reset anchors in the grid without turning them into
            // tempo changes on the audio or judgement clock.
            Time=new Timing([..Time.Measures.Select(m=>new Meter(m.Bar,m.Top,m.Bottom))],
                [..native.Table.ClockTempos813.Select(t=>new Tempo(t.Tick,t.Bpm))]);
            Grid=new BeatGrid(Time);
        }
        nativeTime81=Time;nativeGrid81=Grid;
        NoteScroll813=nativeScroll813;
        if(session.OverrideTiming81 is {} active){
            Time=active;Grid=new BeatGrid(active);NoteScroll813=session.OverrideScroll813;
        }
        UpdateTimingExtent81();
        Timing=new PreviewTiming(Time);
        Divisions=session.Divisions;
        Selected=session.Router.Control.Selection.ToHashSet();
        Track=session.Track;
        InitialRange=Math.Clamp(session.Range,1,15360);
        bool Visible(double t)=>t>=session.Origin&&t<=session.Origin+session.Range;
        long? placed=session.HasLanding?session.NavigationTick:session.Pin?.Tick;
        if(session.Pin is {} anchor){PinnedLane=anchor.Lane;PinnedTick=anchor.Tick;}
        var marked=Selected.Where(i=>(uint)i<Frame.Items.Length&&Visible(Frame.Items[i].Tick))
            .Select(i=>(double)Frame.Items[i].Tick).DefaultIfEmpty(Math.Round(session.Origin)).Min();
        Original=placed is {} tick&&Visible(tick)?tick:marked;
        nativeLast=Last;
        nativeEnd=Math.Min(DeskMotion.Limit,Math.Max(Last+960d,Original+InitialRange));
    }
    internal ComboIndex Combo {get;private set;}=ComboIndex.Empty;
    internal double AirSpan108 {get;private set;}=8;
    internal double AirBottom91 {get;private set;}
    internal double AirTop108 {get;private set;}=8;
    // A resized Hold can still sit directly behind the arrow. Only the
    // renderer uses this fallback. Scoring and sound require an exact mount.
    readonly HashSet<(long Tick,double Center)> holdBridges913=[];
    internal bool HasAirLinks913=>AirStarts109.Count!=0||holdBridges913.Count!=0;
    internal bool VisibleAirLink913(long tick,double left,double width)=>
        AirStarts109.Contains((tick,AirHeads110.KeyX(left),width))||
        holdBridges913.Contains((tick,AirHeads110.KeyX(left+width*.5)));
    internal void Attach(InkPath[] paths){
        groundRows110=null;
        AirSpan108=AirTop108=8;AirBottom91=0;
        foreach(var (row,style) in laneOffsetsR6){
            if(style.Units is >=0 and <1_000_000||(uint)row>=Frame.Items.Length)continue;
            double width=Frame.Items[row].Width;
            AirSpan108=Math.Max(AirSpan108,Math.Abs(LaneXR6(row)+width*.5-8)+width*.5);
        }
        FractionalHoldsR6=false;
        KeyedRamps815.Clear();
        foreach(var path in paths){
            IndexSlide815(path);
            if(path.Pen=="hold"&&path.Nodes[0].LaneX!=path.Nodes[0].X)FractionalHoldsR6=true;
            foreach(var n in path.Nodes){
                AirSpan108=Math.Max(AirSpan108,Math.Abs(n.AxisX-8)+(path.Pen=="line"?0:n.Width*.5));
                AirTop108=Math.Max(AirTop108,n.HeightZ);
                AirBottom91=Math.Min(AirBottom91,n.HeightZ);
            }
        }
        Paths=paths.OrderBy(p=>p.First).ThenByDescending(p=>p.Pen=="line"?0:p.Nodes[0].Width)
            .ThenBy(p=>p.Ex).ThenBy(p=>p.Nodes[0].LaneX).ToArray();
        PathTimes815.Reset(Paths);
        var added=paths.SelectMany(v=>v.EventTicks()).GroupBy(t=>t).OrderBy(g=>g.Key).ToArray();
        ExtraTicks=added.Select(g=>g.Key).ToArray();
        ExtraCounts=added.Select(g=>g.Count()).ToArray();
        PlanCrushR8();
        Voices109(LaneXR6);
        holdBridges913.Clear();
        foreach(var path in paths)
            if(path.Pen=="airhold"&&!path.SharedHead813&&!Coupled109.Contains(path.Id))
                holdBridges913.Add((path.First,AirHeads110.KeyX(path.Nodes[0].AxisX)));
        Combo=ComboIndex.Build(Chart,Paths,Timing,LaneXR6,ArrowDirectionR7);
        Last=ExtraTicks.Length==0?nativeLast:Math.Max(nativeLast,ExtraTicks[^1]);
    }
    internal double Next(double at,bool forward){
        double fallback=double.NaN,candidate=double.NaN;
        if(Chart!=null&&ByTime.Length>0){
            int i=Chart.First(forward?Math.BitIncrement(at):at);
            fallback=forward?Chart.Nodes[0].Tick:nativeLast;
            if(forward&&i<ByTime.Length)candidate=Chart.Nodes[i].Tick;
            if(!forward&&i>0)candidate=Chart.Nodes[i-1].Tick;
        }
        if(ExtraTicks.Length!=0){
            double Best(double x,double y)=>double.IsNaN(x)?y:forward?Math.Min(x,y):Math.Max(x,y);
            fallback=Best(fallback,forward?ExtraTicks[0]:ExtraTicks[^1]);
            int pos=Array.BinarySearch(ExtraTicks,(long)(forward?Math.Floor(at):Math.Ceiling(at)));
            if(pos<0)pos=~pos;else if(forward)pos++;
            if(!forward)pos--;
            if((uint)pos<ExtraTicks.Length)candidate=Best(candidate,ExtraTicks[pos]);
        }
        return !double.IsNaN(candidate)?candidate:!double.IsNaN(fallback)?fallback:at;
    }
    // Preserve an off-grid cursor's phase. Do not round each detent to the
    // nearest integer tick, otherwise e.g. 7 steps can miss the next beat.
    internal static double GridStep(Timing time,double at,int direction,int divisions,double end){
        if(direction==0||!double.IsFinite(at)||!double.IsFinite(end)||end<=0)return at;
        var exact=MeterOrigins.For(time);
        bool reverse=direction<0;
        if(reverse&&at<=0)return 0;
        if(!reverse&&at>=end)return at;
        int i=exact.At(reverse?Math.BitDecrement(at):at);
        double left=1;
        int step=reverse?-1:1;
        while((uint)i<(uint)exact.Marks.Length){
            var m=exact.Marks[i];
            double part=divisions<=0?1:Math.Max(1,m.Beat/divisions);
            double edge=reverse?m.Tick:i+1<exact.Marks.Length?Math.Min(end,exact.Marks[i+1].Tick):end;
            double span=(edge-at)*step;
            if(left*part<=span+1e-8){
                double t=at+step*left*part;
                if(Math.Abs(t-edge)<1e-8)return edge;
                double integer=Math.Round(t);
                if(Math.Abs(t-integer)<1e-8)t=integer;
                return Math.Clamp(t,0,end);
            }
            left-=Math.Max(0,span)/part;
            at=edge;
            if(at<=0||at>=end)return Math.Clamp(at,0,end);
            i+=step;
        }
        return Math.Clamp(at,0,end);
    }
}

// A 16-lane floor observed by a pitched pinhole camera. Coordinates below
// specify distances, not pixels. The projection, its inverse, hit testing,
// grid density, motion slices and long-note UVs share this calibration.
internal static class RoadCamera91 {
    const double FieldLength=5120,EyeHeight=850,Forward=856;
    const double Rise=1140,Run=2386;
    internal const double Visible=.80;
    internal const double Depth=FieldLength*Visible;
    internal const double KeyLength=108.56;
    internal const double Lane=64;
    internal const double Side=67;
    static readonly double Focal=.5/Math.Tan(Math.PI/8); // 45 degree vertical field of view
    static readonly double Cos=Run/Math.Sqrt(Rise*Rise+Run*Run);
    static readonly double Sin=Rise/Math.Sqrt(Rise*Rise+Run*Run);
    static readonly double EyeZ=Forward*Cos+EyeHeight*Sin;
    internal static readonly double Perspective=Cos*Depth/EyeZ;
    internal static readonly double Stretch=1+Perspective;
    internal static readonly double FloorWidth=16*Lane*Focal/EyeZ;
    static double Row(double distance,double height=0){
        double y=EyeHeight-height,d=Forward+distance;
        return .5+Focal*(y*Cos-d*Sin)/(d*Cos+y*Sin);
    }
    internal static readonly double Judge=Row(0);
    internal static readonly double Far=Row(Depth);
    // Keep a vertical slice straight so X always refers to the lane directly
    // underneath. Z8 is the projected height of the base AIR rail at judgement.
    internal static readonly double ZUnit=(Judge-Row(75,233))/((Judge-Far)*8);
    internal static double Scale(double t)=>1/(1+Perspective*t);
    internal static double Invert(double screen,double rise)=>
        (screen-rise)/(Stretch-Perspective*screen);
    internal static double Progress(double t,double curvature)=>
        (1+curvature)*t/(1+curvature*t);
}

internal readonly record struct SightPlane(double Width,double Height,double Start,double Range)
{
    internal PreviewTiming? Clock {get;init;}
    internal double FlightSeconds {get;init;}
    internal static double UnitHeight=>RoadCamera91.ZUnit;
    // The near end of every continuous stroke is evaluated at the current
    // chart time. Discrete heads leave on that tick only while playing.
    internal bool InPlayback {get;init;}
    internal bool PlaybackGrid {get;init;}
    internal NoteSlice813? Motion813 {get;init;}
    internal double PaintStart=>Motion813?.From??Start;
    internal bool Passed(double tick)=>tick<PaintStart||InPlayback&&tick<=Start;
    double PaintDepth(double tick)=>Math.Clamp(Depth(tick),Motion813?.Low??0,1);
    internal double Depth(double tick)=>Motion813?.At(tick)??(Clock!=null&&FlightSeconds>0?
        Clock.Elapsed(Start,tick)/FlightSeconds:(tick-Start)/Range);
    internal double AtDepth(double depth){
        if(depth<=0)return Start;
        if(depth>=1)return Far;
        return Clock!=null&&FlightSeconds>0?Math.Min(Far,Start+Clock.Travel(Start,FlightSeconds*depth)):Start+depth*Range;
    }
    internal double Far=>Motion813?.To??Math.Min(DeskMotion.Limit,Start+Range);
    // Leave room under the floor only when editing or displaying negative Z.
    internal double SkyBottom91 {get;init;}
    internal double NearY=>(Height*RoadCamera91.Judge-Horizon*SkyBottom91*HeightStep)/(1-SkyBottom91*HeightStep);
    internal double Horizon=>Height*RoadCamera91.Far;
    internal double SkySpan {get;init;}
    internal double SkyTop {get;init;}
    internal double Across=>Math.Min(Math.Min(Width*.86,Height*RoadCamera91.FloorWidth),
        SkySpan<=8?Width:Math.Max(1,Width-80)*8/SkySpan);
    internal double HeightStep=>UnitHeight*14/Math.Max(14,Math.Max(SkyTop,-SkyBottom91));
    internal double GroundHeight(double scale){
        // At the horizon a 4.25 DIP skin can be a single coloured row on a
        // 3.4 DIP bar. Give the face room without moving its projected centre,
        // changing the editing hit box or extending the note's lifetime.
        double floor=PlaybackGrid?Math.Clamp(Height*.0115,8,11):4.25;
        // Derivative of the camera projection at the note centre. A key has
        // constant physical depth, so it foreshortens with scale squared.
        double size=(NearY-Horizon)*RoadCamera91.Stretch*RoadCamera91.KeyLength/RoadCamera91.Depth;
        return Math.Max(floor,size*scale*scale);
    }
    // A cap's local plane is centred on its judgement row. Use the same
    // perspective for the pixels, the pick surface and its two resize strips.
    internal double FaceSlope91(double scale,double height){
        double slope=RoadCamera91.Perspective/(RoadCamera91.Stretch*(NearY-Horizon)*scale);
        // The minimum skin height at the horizon must stay in front of the eye.
        return Math.Min(slope,.15/height);
    }
    internal Matrix FaceTransform91(double scale,ref Rect face){
        double mid=Width*.5,row=face.Center.Y;
        double slope=FaceSlope91(scale,face.Height);
        face=new Rect(face.Left-mid,-face.Height*.5,face.Width,face.Height);
        return new Matrix(1,0,0,-mid*slope,1-row*slope,-slope,mid,row,1);
    }
    internal Point FacePoint91(Point at,double row,double scale,double height){
        double dy=at.Y-row;
        if(Math.Abs(dy)>height+7)return at;
        double slope=FaceSlope91(scale,height);
        // At very small scales the extra targeting tolerance remains screen-sized.
        double k=1+Math.Clamp(dy*slope,-.1,.1);
        return new Point(Width*.5+(at.X-Width*.5)/k,row+dy/k);
    }
    internal double AirHeight(double scale)=>Math.Max(5.5,Math.Min(Height*.042,Across*.042)*scale);
    internal Rect AirRect(double x,double y,double width,double z){
        double h=Math.Max(5.5,Math.Min(width*.62,Height*.134*z));
        return new Rect(x,y-h*.34,width,h);
    }
    internal double SearchMargin=>Math.Max(10,Math.Max(Height*.10,GroundHeight(1)*.5)+1);
    internal double Scale(double tick)=>RoadCamera91.Scale(PaintDepth(tick));
    internal Point Project(double tick,double lane,double high=0){
        double u=PaintDepth(tick);
        double z=RoadCamera91.Scale(u);
        double y=NearY-(NearY-Horizon)*(RoadCamera91.Stretch*u*z+Math.Clamp(high,Math.Min(-20,SkyBottom91),Math.Max(20,SkyTop))*HeightStep*z);
        return new Point(Width*.5+(lane-8)*Across*z/16,y);
    }
    internal double UnderPointer(double y){
        double r=Math.Clamp((NearY-y)/(NearY-Horizon),0,1);
        return AtDepth(RoadCamera91.Invert(r,0));
    }
}
