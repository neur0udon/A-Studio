using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using System.Globalization;

namespace AStudio;

internal sealed partial class DesktopWindow {
    Point? clockAim813;
    // Use one sample for the floor layer and the two labels, even when playback
    // is moving or a note scrolls in a separate (possibly reversed) time slice.
    readonly record struct PointerStamp813(long Tick,double MusicTick,Rect Area,double? Lane);
    PointerStamp813? floorStamp814;
    sealed record ClockText813(double Music,long Chart,string[] Rows);
    ClockText813? clockText813;
    static readonly IBrush ClockFill813=Brush("#6106111E"),ClockCaption814=Brush("#D4CCE0ED");
    static readonly Pen ClockRim813=new(Brush("#345D8AA4"),.8);
    static readonly Pen ClockRow814=new(Brush("#ACDAD2FF"),1.45),
        ClockAxis814=new(Brush("#95D5CBFF"),1.3);
    void HideClock813(){
        if(clockAim813==null)return;
        clockAim813=null;
        road.InvalidateVisual();
    }
    void TrackClock813(PointerEventArgs e){
        if(e.Pointer.Type!=PointerType.Mouse){HideClock813();return;}
        var point=e.GetPosition(road);
        if(clockAim813==point)return;
        clockAim813=point;
        road.InvalidateVisual();
    }
    // Anchor to the BPM readout. Never chase the pointer or cover another editor.
    Rect ClockRect813(SightPlane p,Point mouse,Rect bar){
        double inset=Math.Clamp(p.Width*.02,12,32);
        double width=p.Width<960?150:p.Width>=1800?184:166;
        double height=p.Width<960?49:p.Width>=1800?59:54;
        double y=Math.Clamp(p.Horizon*.18,10,22)+(p.Width<720?28:p.Width>=1800?40:34);
        var box=new Rect(Math.Round(p.Width-inset-width),Math.Round(y),width,height);
        if(box.Left<8||box.Bottom>p.Height-6||box.Inflate(5).Contains(mouse)||
           bar.Width>0&&box.Intersects(bar))return default;
        if(coordCard110.IsVisible&&coordCard110.TranslatePoint(default,road) is {} origin&&
           box.Intersects(new Rect(origin,coordCard110.Bounds.Size).Inflate(5)))return default;
        return box;
    }
    double PointerLane814(SightPlane plane,Point at,long tick){
        if(aim==at&&roadTool is not ("select" or "width")&&pathBlock==null){
            if(actionTip==tick&&proposal is {} owner)return owner.ActionPoint(tick).AxisX;
            if(tip is {} point&&point.Tick==tick)return point.AxisX;
            if(brushHover is {} h&&h.Plane==plane&&h.Tick==tick)return h.X+h.Width*.5;
        }
        // Invert the road at the actual mouse depth. Snapping Y first makes
        // the lane jump sideways at every beat boundary near the horizon.
        double raw=plane.UnderPointer(at.Y);
        double pitch=plane.Across*plane.Scale(raw)/16;
        return Math.Clamp(8+(at.X-plane.Width*.5)/pitch,0,16);
    }
    PointerStamp813? PointerClock813(){
        if(clockAim813 is not {} at||!CanPreviewRoad||road.Data is not {} data||
           RoadCaptured||TimingEditing81||volumePanel81.IsVisible||skyMenu109!=null||widthMenu110!=null||
           fillCover108.IsVisible||overview.Dragging||!double.IsFinite(at.X+at.Y))return null;
        var p=road.Plane;
        if(at.X<0||at.Y<0||at.X>=p.Width||at.Y>=p.Height||p.Far<=p.Start||p.Across<=0)return null;
        var bar=AirBarState110() is {} panel?BarArea110(p,panel):default;
        if(bar.Width>0&&bar.Contains(at))return null;
        long tick;
        double? lane=null;
        if(sliceTick is long locked){
            if(locked<p.Start||locked>p.Far||!ActiveSectionR3(p).Inflate(6).Contains(at))return null;
            tick=locked;
        }else{
            if(!FloorSnapR2(p,data,at,roadTool is "air" or "down",out var snap))return null;
            tick=snap.Tick;
            if(roadTool is not ("select" or "width")&&aim==at&&pathBlock==null)
                tick=beatHint??actionTip??tip?.Tick??brushHover?.Tick??tick;
            if(tick<p.Start||tick>p.Far)return null;
            double axis=PointerLane814(p,at,tick);
            if(double.IsFinite(axis)&&axis>=0&&axis<=16)lane=axis;
        }
        var rect=ClockRect813(p,at,bar);
        return new(tick,MusicTick933(data.Timing,tick,delay),rect,lane);
    }
    // Offset is in seconds and can cross a real tempo change. Never quantize to
    // milliseconds or use a scrolling BPM. The edit coordinate stays exact.
    static double MusicTick933(PreviewTiming timing,long tick,double offset)=>
        Math.Round(timing.ShiftTick(tick,-offset),MidpointRounding.AwayFromZero);
    static string TickText933(double value){
        if(!double.IsFinite(value))return "—";
        var format=Math.Abs(value)>9_999_999_999?"0.###E+0":"0";
        return (value==0?0:value).ToString(format,CultureInfo.InvariantCulture)+" tick";
    }
    void PaintPointerGuides814(DrawingContext g,SightPlane p){
        floorStamp814=PointerClock813();
        // A locked AIR section already has its own X/Z crosshair.
        if(floorStamp814 is not {Lane:double x} stamp)return;
        g.DrawLine(ClockAxis814,p.Project(p.Start,x),p.Project(p.Far,x));
        g.DrawLine(ClockRow814,p.Project(stamp.Tick,0),p.Project(stamp.Tick,16));
    }
    void PaintPointerClock813(DrawingContext g){
        if(floorStamp814 is not {} stamp||stamp.Area.Width<=0)return;
        var box=stamp.Area;
        double size=box.Width<160?12:box.Width>180?14:13;
        if(clockText813 is not {} saved||!saved.Music.Equals(stamp.MusicTick)||saved.Chart!=stamp.Tick){
            clockText813=saved=new(stamp.MusicTick,stamp.Tick,[
                "音乐时间",TickText933(stamp.MusicTick),"谱面时间",TickText933(stamp.Tick)
            ]);
        }
        g.DrawRectangle(ClockFill813,ClockRim813,box,6,6);
        for(int i=0;i<saved.Rows.Length;i++){
            bool caption=i%2==0;
            var row=road.PanelText(saved.Rows[i],size,caption?ClockCaption814:Text,BarFace110,
                                   caption?0:box.Width-4*size-29);
            double y=box.Center.Y+(i<2?-1:1)*box.Height*.195;
            row.Draw(g,new Point(caption?box.X+10:box.Right-10-row.Width,Math.Round(y-row.Height*.5)));
        }
    }
}
