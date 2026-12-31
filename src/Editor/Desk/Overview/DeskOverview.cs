using Avalonia.Media.TextFormatting;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using System.Globalization;

namespace AStudio;

// Coordinates are DIPs. Pointer capture updates a temporary viewport only.
internal sealed partial class DeskOverview : Control
{
    static IBrush Ink(string rgb)=>new SolidColorBrush(Color.Parse(rgb));
    static readonly IBrush Back=Ink("#101924"),Window=Ink("#2568F4DA"),Mint=Ink("#68F4DA"),
        Light=Ink("#E1F3FA"),Muted=Ink("#9BB4CA"),Track=Ink("#0B1320");
    static readonly IBrush[] Notes=[Ink("#7189A7"),Ink("#F5BD5F"),Ink("#62DACF"),Ink("#71ADFF"),Ink("#FF8079"),Ink("#88EA9B")];
    static readonly Pen Edge=new(Mint,1.3),Bar=new(Ink("#3F5369")),Beat=new(Ink("#2B3C50")),
        Marker=new(Light,1.5),Hover=new(Mint,1);
    static readonly Typeface Font=new(EditorFonts.Family);
    readonly DeskSession session;
    internal double? PlaybackTick,PlaybackEnd;
    internal InkPath[] Paths {get;set;}=[];
    InkPath[] shownPaths=[];
    RevisionKey? revision;
    double? hover;
    long last;
    double initialFar;
    ImmutableArray<M11.Signature> meters;
    M11.Timing? shownTiming81;
    MeterOrigins origins81=null!;
    BeatGrid grid81=null!;
    readonly Dictionary<(string,IBrush),TextLayout> labels=[];
    DeskOverviewScale cached;
    (int Count,int Color)[] bins=[];
    GridMark[] marks=[];

    void ClearLabels(){
        foreach(var item in labels.Values)item.Dispose();
        labels.Clear();
    }
    internal DeskOverview(DeskSession session,Func<bool> prepare,Action repaint,Action<long?,double> land){
        DetachedFromVisualTree+=(_,_)=>ClearLabels();
        this.session=session;this.prepare=prepare;this.repaint=repaint;this.land=land;
        Height=43;Focusable=false;ClipToBounds=true;
        Cursor=new Cursor(StandardCursorType.Hand);
        Hook();
    }

    // The transport owns the seek limit, the viewport and the current tick.
    // Only the density index depends on the document or the project paths.
    double chartRange=3840;
    long chartEnd;
    double Clock=>PlaybackTick??session.Origin;
    internal void Follow(double tick,double range,double end){
        PlaybackTick=tick;chartRange=range;
        chartEnd=(long)Math.Clamp(Math.Ceiling(Math.Max(end,tick)),1,DeskMotion.Limit);
        InvalidateVisual();
    }
    DeskOverviewScale Map(){
        var doc=session.Doc;
        var frame=doc.View;
        bool changed=revision!=frame.Key||shownPaths!=Paths;
        bool newDocument=revision?.Document!=frame.Key.Document;
        if(newDocument){
            // Keep the initial editing area reachable when jumping back to
            // the first measure, even if that area has no notes yet.
            initialFar=session.Origin+session.Range;
        }
        var timing=session.OverrideTiming81;
        bool timingChanged=newDocument||!ReferenceEquals(shownTiming81,timing);
        if(timingChanged){
            // Project timing can change without a native revision. Invalidate
            // both cached bar edges and beat marks, even on the same bar.
            origins81=timing==null?doc.ExactMeters:MeterOrigins.For(timing);
            meters=timing==null?doc.Signatures:origins81.Marks;
            grid81=timing==null?new BeatGrid(doc):new BeatGrid(timing);
            shownTiming81=timing;
            cached=default;
        }
        if(changed)Index110();
        var map=new DeskOverviewScale(Bounds.Width,chartEnd>0?chartEnd:DeskOverviewScale.Extent(last,
            Math.Max(initialFar,PlaybackEnd??session.Origin+session.Range),session.Cursor?.Tick??0,meters));
        if(chartEnd>0)map=map.Follow110(origins81,Clock,changed?default:cached);
        if(changed||timingChanged||cached!=map){
            Window110(map);
            shownPaths=Paths;cached=map;revision=frame.Key;
        }
        return map;
    }

    TextLayout Caption(string text,IBrush brush){
        var key=(text,brush);
        if(labels.TryGetValue(key,out var item))return item;
        item=new TextLayout(text,Font,10.5,brush);
        labels.Add(key,item);
        return item;
    }

    public override void Render(DrawingContext dc){
        base.Render(dc);
        if(labels.Count>=384)ClearLabels();
        dc.DrawRectangle(Back,null,new Rect(Bounds.Size));
        if(Bounds.Width<32||Bounds.Height<20)return;
        var map=drag?.Map??Map();
        double y=Bounds.Height>=36?18:3,b=Bounds.Height-5;
        dc.DrawRectangle(Track,null,new Rect(map.Left,y,map.Span,b-y),3,3);
        if(map.Local110)PaintBands110(dc,map,y,b);
        var rect=Thumb(map,VisualOrigin);
        dc.DrawRectangle(Window,null,rect,2,2);
        double previous=-100,previousBar=-100;
        if(!map.Local110)foreach(var m in marks){
            double px=map.ToX(m.Tick);
            if(m.IsBar){
                if(px-previousBar<7)continue;
                previousBar=px;
            }else if(px-previous<5)continue;
            previous=px;
            dc.DrawLine(m.IsBar?Bar:Beat,new Point(px,m.IsBar?y:b-4),new Point(px,b));
        }
        for(int i=0;i<bins.Length;i++){
            var (count,colour)=bins[i];
            if(count==0)continue;
            double px=binXR6[i];
            double h=Math.Min(b-y-2,5+5*Math.Log2(count+1));
            dc.DrawRectangle(Notes[colour],null,new Rect(px-1.1,b-h-1,2.2,h));
        }
        dc.DrawRectangle(null,Edge,rect,2,2);
        if(rect.Width<16){
            var top=rect.Center.X;
            dc.DrawRectangle(Mint,null,new Rect(Math.Clamp(top-7,map.Left,map.Right-14),y,14,2),1,1);
        }
        if(rect.Width>28&&rect.Height>10){
            double m=rect.Center.X;
            for(int offset=-2;offset<=2;offset+=4)
                dc.DrawLine(Dragging?Marker:Hover,new Point(m+offset,y+3),new Point(m+offset,Math.Min(y+10,b-2)));
        }
        if(PlaybackTick!=null){
            var clock=VisualOrigin;
            double px=map.ToX(clock);
            dc.DrawLine(Marker,new Point(px,y-2),new Point(px,b+1));
            dc.DrawRectangle(Light,null,new Rect(px-2.5,y-2,5,3),1,1);
        }else if(VisualCursor is {} cursor){
            double px=map.ToX(cursor.Tick);
            dc.DrawLine(Marker,new Point(px,y-2),new Point(px,b+1));
            dc.DrawRectangle(Light,null,new Rect(px-2.5,y-2,5,3),1,1);
        }
        long? focus=map.Local110?null:VisualCursor?.Tick;
        if(hover is {} hx){
            focus=map.ToTick(hx);
            double px=map.ToX(focus.Value);
            dc.DrawLine(Hover,new Point(px,y),new Point(px,b));
        }
        if(y<17||map.Span<95)return;
        if(map.Local110){PaintLabels110(dc,map,focus);return;}
        var left=Caption("0",Muted);
        var right=Caption(map.End.ToString("N0",CultureInfo.InvariantCulture)+" t",Muted);
        double next=map.Left+left.Width+10,limit=map.Right-right.Width-10;
        left.Draw(dc,new Point(map.Left,1));
        right.Draw(dc,new Point(map.Right-right.Width,1));
        double reservedFrom=double.PositiveInfinity,reservedTo=double.PositiveInfinity;
        if(focus is long tick){
            var label=Caption(tick.ToString("N0",CultureInfo.InvariantCulture)+" t",Mint);
            if(limit-next>=label.Width){
                double px=Math.Clamp(map.ToX(tick)-label.Width/2,next,limit-label.Width);
                reservedFrom=px-10;reservedTo=px+label.Width+10;
                label.Draw(dc,new Point(px,1));
            }
        }
        foreach(var m in marks){
            if(!m.IsBar||m.Tick==0)continue;
            double px=map.ToX(m.Tick);
            if(px<next||px>=limit)continue;
            var label=Caption("#"+(m.Bar+1).ToString(CultureInfo.InvariantCulture),Muted);
            if(px+label.Width>limit||px<reservedTo&&px+label.Width>reservedFrom)continue;
            label.Draw(dc,new Point(px,1));
            next=px+Math.Max(54,label.Width+12);
        }
    }
}
