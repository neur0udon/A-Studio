using Avalonia;
using Avalonia.Media;

namespace AStudio;
internal sealed partial class PreviewSurface {
    internal HashSet<Guid> Marked {get;}=[];
    static readonly IBrush LineBright=B("90F5BD"),CrushBright=B("FF89D6");
    static readonly Pen LineTrace=new(LineBright,1.45),CrushTrace=new(CrushBright,1.4),
        MarkedTrace=new(Mint,1.8),NodeSeam=new(White,1.35);
    // Keep actual widths while resolving a legacy Air Slide's incoming code once per segment.
    static PenNode SampleEndR7(InkPath path,int end){
        var b=path.Nodes[end];
        return b with{Curve=PenCurve.Kind(path.Pen,b)};
    }
    static RailPoint Slice(SightPlane p,PenNode a,PenNode b,double at,bool sky)=>
        RailSampleR5(p,a,b,at,sky,CornerR5.Ratio(a,b,at));
    static RailPoint RailSampleR5(SightPlane p,PenNode a,PenNode b,double at,bool sky,double progress){
        var (t,h)=PenCurve.OnPath813(a,b,b.Curve,progress);
        double x=a.LaneX+(b.LaneX-a.LaneX)*t,w=a.Width+(b.Width-a.Width)*t;
        double z=sky?a.HeightZ+(b.HeightZ-a.HeightZ)*h:0;
        var l=p.Project(at,x,z);
        return new(l.X,p.Project(at,x+w).X,l.Y,p.Scale(at));
    }
    internal static Rect InkBox(SightPlane p,string pen,PenNode n){
        if(ArrowGlyph.Valid(pen))return AirDiagonal.Project(p,pen,n,out var d)?d.Bounds:ArrowBox(p,n);
        if(pen=="line"){
            var pt=p.Project(n.Tick,n.AxisX,n.HeightZ);
            return new Rect(pt.X-7,pt.Y-7,14,14);
        }
        bool sky=pen is "crush" or "airhold" or "action";
        double z=pen is "line" or "crush"?n.HeightZ:sky?8:0;
        var a=p.Project(n.Tick,n.LaneX,z);
        var b=p.Project(n.Tick,n.LaneX+n.Width,z);
        double h=sky?p.AirHeight(p.Scale(n.Tick)):p.GroundHeight(p.Scale(n.Tick));
        return new Rect(a.X,a.Y-h*(sky?1:.5),Math.Max(1,b.X-a.X),h);
    }
    internal bool PathSection(DrawingContext g,SightPlane p,InkPath v,int i,bool selected,bool sharedHold=false,bool shareSlide=false){
        if(v.CrushColor==35&&(p.InPlayback||!Editing))return false;
        var a=v.Nodes[i-1];var b=SampleEndR7(v,i);
        double start=Math.Max(p.PaintStart,a.Tick),end=Math.Min(p.Far,b.Tick);
        // A same-beat segment occupies one X/Z plane. Include that plane on
        // the paused judgement line, and remove it exactly on the playing tick.
        bool instant=a.Tick==b.Tick&&v.Pen is ("line" or "crush");
        if(instant?p.Passed(a.Tick)||a.Tick>p.Far:end<=start)return false;
        // A straight segment in lane/time space can cross a tempo boundary.
        // Subdivide only where the clock changes, keeping steady-tempo edges straight.
        int count=!instant&&p.Clock!=null&&p.Clock.Crosses(start,end)?24:1;
        bool sky=v.Sky;
        if(b.Curve!=0){
            double reach=(v.Pen=="line"?Math.Abs(b.AxisX-a.AxisX):Math.Max(Math.Abs(b.LaneX-a.LaneX),Math.Abs(b.LaneX+b.Width-a.LaneX-a.Width)))*p.Across*p.Scale(start)/16;
            if(sky){
                // A pure vertical bend can have zero horizontal reach.
                double rise=Math.Abs(b.HeightZ-a.HeightZ)*p.HeightStep*(p.NearY-p.Horizon)*p.Scale(start);
                reach=Math.Max(reach,rise);
                if(!instant){
                    double depth=p.Depth(end)-p.Depth(start);
                    count=Math.Max(count,(int)Math.Clamp(Math.Ceiling(60*Math.Abs(depth)),1,80));
                }
            }
            // Linear interpolation error <= max|f''| / (8 * n^2). Cubic smoothstep has max 6.
            double visible=instant?1:(end-start)/(b.Tick-a.Tick);
            count=Math.Max(count,(int)Math.Clamp(Math.Ceiling(Math.Sqrt(4*reach)*visible),4,96));
        }
        Span<double> knots=stackalloc double[b.Curve>=8?PenCurve.MaxSamples813:0];
        if(b.Curve>=8){
            double lo=instant?0:CornerR5.Ratio(a,b,start),hi=instant?1:CornerR5.Ratio(a,b,end);
            int detail=b.Curve>=28?160:88;
            count=PenCurve.Grid813(knots,b.Curve,lo,hi,
                Math.Max(count,Math.Max(12,(int)Math.Ceiling(detail*(hi-lo)))))-1;
        }
        Span<RailPoint> samples=stackalloc RailPoint[count+1];
        Span<double> ticks=stackalloc double[sky?count+1:0];
        for(int k=0;k<=count;k++){
            double at;
            if(b.Curve>=8){
                double u=knots[k];
                at=a.Tick+(b.Tick-a.Tick)*u;
                samples[k]=RailSampleR5(p,a,b,at,sky,u);
            }else{
                at=instant?a.Tick:start+(end-start)*k/count;
                samples[k]=instant?RailSampleR5(p,a,b,at,true,(double)k/count):Slice(p,a,b,at,sky);
            }
            if(sky)ticks[k]=k==0?start:k==count?end:at;
        }
        if(sky){
            PaintAirRail815(g,p,samples,ticks,v.Pen=="crush",v.CrushColor,selected,
                start>a.Tick||p.InPlayback&&start==p.Start,end<b.Tick);
            return true;
        }
        if(p.Motion813 is {Velocity:0}){
            if(v.Pen=="slide"&&!b.HideLineR8)DrawFrozenGuide815(g,samples);
            return true;
        }
        if(p.Motion813 is {Velocity:<0})samples.Reverse();
        var body=RibbonContour(samples,0,1);
        bool hold=v.Pen=="hold";
        var feather=RibbonContour(samples,.17,.83);
        var inner=RibbonContour(samples,.46,.54);
        bool hasStart=i==1&&!a.Guide&&!v.SharedHead813;
        if(sharedHold||shareSlide){
            long from=a.Tick,to=b.Tick;
            if(shareSlide&&Data!=null&&Data.KeyedRamps815.TryGetValue(v,out long through)&&a.Tick<through){
                hasStart=true;
                from=v.First;
                to=through;
            }
            TintStrip(g,p,from,to,samples,hold?(hasStart?0:2):hasStart?4:5,body,feather,inner);
        }
        else{
            IBrush paint=hold?Coat(p,a.Tick,b.Tick,hasStart?HoldFull:HoldEnd):hasStart?Coat(p,a.Tick,b.Tick,SlideStart):SlideMid;
            using(g.PushOpacity(.40))g.DrawGeometry(paint,null,body);
            using(g.PushOpacity(.62))g.DrawGeometry(paint,null,feather);
            using(g.PushOpacity(.85))g.DrawGeometry(paint,null,inner);
        }
        if(sharedHold){
            if(complexHolds)HighlightMask(g,p,a.Tick,b.Tick,a.LaneX,a.LaneX+a.Width,body);
            else HighlightCrossings(g,p,a.X,a.Width,a.Tick,b.Tick);
        }
        RibbonDividers(g,p,samples,body,hold);
        bool centerLine=!hold&&!b.HideLineR8;
        if(sharedHold||shareSlide){
            RecordStrip(samples,body,feather,inner,hold,v.Id,centerLine,selected);
            return true;
        }
        if(centerLine){
            g.DrawGeometry(SlideHalo,null,RibbonContour(samples,-1.85,1.85,true));
            g.DrawGeometry(SlideCore,null,RibbonContour(samples,-1,1,true));
            g.DrawGeometry(SlideShine,null,RibbonContour(samples,-.85,-.6,true));
        }
        if(selected)g.DrawGeometry(null,MarkedTrace,body);
        return true;
    }
    // Keep the full InkBox for selection. Match the physical short note's
    // horizontal inset, height, shadow and outline in both previews and edits.
    static Rect PaintTapR8(DrawingContext g,SightPlane p,PenNode node,Variant kind,bool picked){
        var slot=InkBox(p,"tap",node);
        double dx=Math.Min(slot.Width*.08,1.5);
        var body=new Rect(slot.Left+dx,slot.Top,slot.Width-2*dx,slot.Height);
        if(!GroundFace91(g,p,body,NoteSkin.Family(kind,""),node.Width,p.Scale(node.Tick),picked)){
            Box(g,kind==Variant.Tap?BForTap:Gold,DarkPen,body.Left,body.Top,body.Width,body.Height,2);
            Box(g,Highlight,null,body.Left+1.5,body.Top+1,body.Width-3,1.3,1);
        }
        return body;
    }
    void TapLabelR8(DrawingContext g,Variant kind,Rect body,bool picked){
        if(!picked&&(!Assist||body.Height<8))return;
        string title="TAP";
        if(kind!=Variant.Tap){
            string dir=ShortCodes.Get(kind).Dir;
            title=body.Width>58?"EX "+dir:dir;
        }
        double font=body.Height>=12?10:8,room=font*.63*title.Length+5;
        if(room+3>body.Width)return;
        double left=body.Left+2,y=body.Center.Y;
        Box(g,NoteSkin.Badge,null,left,y-Math.Min(body.Height,font+2)*.5,room,Math.Min(body.Height,font+2),2);
        Print(g,title,left+room*.5,y,font,White,true,room-1);
    }
    static string GroundFace(string pen,bool ex,int i,bool last,bool airTail)=>
        last&&airTail?"ahtapend":ex&&i==0?"extap":last?pen+"end":pen;
    internal static void PaintVertex(DrawingContext g,SightPlane p,string pen,bool ex,PenNode n,int i,bool last,bool picked,bool guides=true,double? seconds=null,bool inverted=false,bool airTail=false){
        if(ArrowGlyph.Valid(pen)){PaintArrow(g,p,pen,n,picked,seconds,inverted);return;}
        if(p.Passed(n.Tick)||n.Tick>p.Far)return;
        if(pen=="tap"){PaintTapR8(g,p,n,ex?Variant.ExUp:Variant.Tap,picked);return;}
        if(n.Guide&&!airTail){
            if(picked)g.DrawEllipse(null,Outline,p.Project(n.Tick,n.AxisX,pen=="crush"?n.HeightZ:0),4,4);
            return;
        }
        if(pen is "line" or "airhold"){
            if(picked)g.DrawEllipse(LineBright,null,p.Project(n.Tick,n.AxisX,n.HeightZ),3,3);
            return;
        }
        var slot=InkBox(p,pen,n);
        var rect=slot.Deflate(Math.Min(1.5,Math.Min(slot.Width*.06,slot.Height*.08)));
        if(guides&&(pen is "line" or "crush" or "airhold")&&(pen!="line"||n.HeightZ>0)){
            var foot=p.Project(n.Tick,n.AxisX);
            g.DrawLine(pen=="crush"?CrushTrace:LineTrace,new Point(rect.Center.X,rect.Bottom),foot);
            g.DrawEllipse(pen=="crush"?CrushBright:LineBright,null,foot,1.85,1.85);
        }
        var family=pen switch {
            "hold" or "slide"=>GroundFace(pen,ex,i,last,airTail),
            "line" or "airhold"=>i==0?"ahtap":last?"ahtapend":"ahact",
            _=>null
        };
        if(pen is "hold" or "slide"){
            double inset=Math.Min(slot.Width*.08,1.5);
            rect=new Rect(slot.Left+inset,slot.Top,slot.Width-2*inset,slot.Height);
            if(GroundFace91(g,p,rect,family,n.Width,p.Scale(n.Tick),picked))return;
        }
        if(pen=="crush")PaintCrush(g,rect);
        else if(!NoteSkin.Paint(g,family,n.Width,rect)){
            g.DrawRectangle(Panel,CrushTrace,rect,2,2);
            g.DrawLine(CrushTrace,new Point(rect.X+2,rect.Center.Y),new Point(rect.Right-2,rect.Center.Y));
        }
        if(picked)g.DrawRectangle(null,Outline,slot.Inflate(1.1),2,2);
    }
    void PaintProjectTap(DrawingContext g,SightPlane p,InkPath v,bool picked){
        var kind=v.Ex?Shape.Lookup(2,v.TapEffectR8??2)??Variant.ExUp:Variant.Tap;
        var body=PaintTapR8(g,p,v.Nodes[0],kind,picked);
        TapLabelR8(g,kind,body,picked);
    }
    static (int First,int Stop) VisibleInkNodes(SightPlane p,InkPath v){
        int lo=0,hi=v.Nodes.Length;
        while(lo<hi){
            int mid=(lo+hi)/2;
            if(p.Passed(v.Nodes[mid].Tick))lo=mid+1;else hi=mid;
        }
        int stop=lo;
        while(stop<v.Nodes.Length&&v.Nodes[stop].Tick<=p.Far)stop++;
        return (lo,stop);
    }
    void PaintInkVertex(DrawingContext g,SightPlane p,InkPath v,int i,bool picked){
        bool last=i==v.Nodes.Length-1;
        PaintVertex(g,p,v.Pen,v.Ex,v.Nodes[i],i,last,picked,false,
            airTail:last&&Air&&Data?.Combo.HasAirTail814(v)==true);
        if(i==0&&v.ExAnchor814&&(picked||Assist)&&!p.Passed(v.First)&&v.First<=p.Far){
            var node=v.Nodes[0];
            var slot=InkBox(p,v.Pen,node);
            double dx=Math.Min(slot.Width*.08,1.5);
            TapLabelR8(g,Shape.Lookup(2,v.TapEffectR8??2)??Variant.ExUp,
                new Rect(slot.Left+dx,slot.Top,slot.Width-2*dx,slot.Height),picked);
        }
    }
    internal void DrawInk(DrawingContext g,SightPlane p,InkPath v,bool picked,
        ref int count,ref int elevated,ref int paths,ref int selected,bool paintBody=true,bool paintCaps=true){
        if(p.Passed(v.Last)||v.First>p.Far)return;
        if(v.Pen=="tap"){
            if(!paintCaps)return;
            if(!v.Ex||!PaintStackSlot(g,p,new(v.Id,-1)))PaintProjectTap(g,p,v,picked);
            count++;if(picked)selected++;
            return;
        }
        var (lo,stop)=VisibleInkNodes(p,v);
        int part=picked?PartR5(v):-1;
        if(paintBody)for(int i=Math.Max(1,lo);i<=Math.Min(v.Nodes.Length-1,stop);i++){
            if(PathSection(g,p,v,i,picked&&(part<0||Parts.Has(v.Id,i-1)),shareSlide:!paintCaps&&v.Pen=="slide"))paths++;
        }
        if(!paintCaps)return;
        if(v.Pen=="crush"&&v.CrushInterval is uint interval){
            var clock=new CrushRunR8(v.First,v.Last,interval);
            Rect? previous=null;
            foreach(long tick in clock.Visible(p.PaintStart,p.Far,p.Passed(p.PaintStart),CrushBudgetR8)){
                var box=ActionBox(p,v,tick);
                PaintCrushHitR8(g,box,picked&&(part<0||Parts.Has(v.Id,CornerR5.End(v.Nodes,tick)-1)),tick,ref previous);
                count++;elevated++;
            }
            if(Editing&&!p.InPlayback)for(int i=stop-1;i>=lo;i--){
                var knot=v.Nodes[i];
                bool chosen=picked&&(part<0||Parts.Touches(v.Id,i));
                PaintCrushHandleR8(g,p.Project(knot.Tick,knot.AxisX,knot.HeightZ),chosen);
                if(chosen)selected++;
            }
            return;
        }
        if(ArrowGlyph.Valid(v.Pen)){
            var n=v.Nodes[0];
            bool joined=Data?.VisibleAirLink913(n.Tick,n.LaneX,n.Width)==true;
            PaintArrow(g,p,v.Pen,n,picked,ArrowTimeR5(p),v.Inverted,joined);
            count++;elevated++;if(picked)selected++;
            return;
        }
        for(int i=stop-1;i>=lo;i--){
            bool nodePicked=picked&&(part<0||Parts.Touches(v.Id,i));
            if(i==0&&v.SharedHead813){
                if(nodePicked)g.DrawEllipse(null,Outline,p.Project(v.First,v.Nodes[0].AxisX,v.Sky?v.Nodes[0].HeightZ:0),4,4);
                continue;
            }
            if(i==0&&HideSelection&&Data?.Coupled109.Contains(v.Id)==true){
                count++;elevated++;continue;
            }
            bool explicitMode=v.Pen=="line"||v.Actions!=null;
            // A tick-bound Action belongs to the final node of that tick.
            if(v.Actions is {Length:>0}&&(i+1==v.Nodes.Length||v.Nodes[i+1].Tick!=v.Nodes[i].Tick)&&
               Array.BinarySearch(v.Actions,v.Nodes[i].Tick)>=0){
                count++;elevated++;if(nodePicked)selected++;
                continue;
            }
            if(explicitMode&&i>0&&i<v.Nodes.Length-1){
                if(Editing&&!HideSelection){
                    var knot=v.Nodes[i];
                    var c=p.Project(knot.Tick,knot.AxisX,knot.HeightZ);
                    g.DrawEllipse(LineBright,null,c,2.8,2.8);
                    if(nodePicked)g.DrawEllipse(null,Outline,c,5,5);
                }
                count++;elevated++;if(nodePicked)selected++;
                continue;
            }
            if(v.Pen!="slide"||!PaintStackSlot(g,p,new(v.Id,-1,i)))
                PaintInkVertex(g,p,v,i,nodePicked);
            count++;if(v.Sky)elevated++;if(nodePicked)selected++;
        }
        // A live continuation may contain only its last two nodes, while
        // the event list still spans the entire previously committed path.
        if(v.Pen=="line"&&v.Actions is {Length:>0} times&&
           (times[0]<v.First||times[^1]>v.Last)){
            int first=Array.BinarySearch(times,v.First);
            if(first<0)first=~first;
            int after=Array.BinarySearch(times,v.Last);
            after=after<0?~after:after+1;
            if(first>=after)return;
            v=v with{Actions=times[first..after],ActionWidths81=v.ActionWidths81?[first..after]};
        }
        PaintActions(g,p,v,picked&&part<0,ref count,ref elevated,ref selected);
    }
    void DrawPaths(DrawingContext g,PerspectiveData d,SightPlane p,bool sky,ref int count,ref int elevated,ref int paths,ref int selected){
        if(sky&&!Air)return;
        if(!sky){
            foreach(var v in onStage815){
                if(v.Pen!="slide")continue;
                DrawInk(g,p,v,Editing&&!HideSelection&&Marked.Contains(v.Id),
                        ref count,ref elevated,ref paths,ref selected,true,false);
            }
            FinishStrips(g);
        }
        foreach(var v in onStage815){
            // The matched head precedes its rail regardless of creation order.
            bool joined=ArrowGlyph.Valid(v.Pen)&&d.VisibleAirLink913(v.First,v.Nodes[0].LaneX,v.Nodes[0].Width);
            if(joined?!Air||sky:sky!=v.Sky)continue;
            if(HideSelection&&ArrowGlyph.Valid(v.Pen)&&v.First<=p.Start)continue;
            DrawInk(g,p,v,Editing&&!HideSelection&&Marked.Contains(v.Id)&&MarkedAction?.Id!=v.Id,ref count,ref elevated,ref paths,ref selected,sky,true);
        }
    }
}
