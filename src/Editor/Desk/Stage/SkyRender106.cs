using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace AStudio;

internal sealed partial class PreviewSurface {
    internal (Guid Id,long Tick)? MarkedAction {get;set;}
    // Face detail lives entirely inside the projected key. Reuse the same
    // small set of gradients and bevels even for a dense periodic Crush.
    static class AirFaces815 {
        static IBrush Gloss(bool across,params (double,string)[] colors)=>new ImmutableLinearGradientBrush(
            Ramp(colors),startPoint:new RelativePoint(0,0,RelativeUnit.Relative),
            endPoint:new RelativePoint(across?1:0,across?0:1,RelativeUnit.Relative));
        internal static readonly Pen Frame=new(B("FFF2FF"),1.12);
        internal static readonly IBrush Crush=Gloss(false,
            (0,"EEE4FF"),(.12,"C096FF"),(.32,"AB60F9"),(.49,"772BC8"),
            (.55,"5A21A4"),(.79,"8E47F7"),(.94,"C493FF"),(1,"6942D7"));
        internal static readonly IBrush Crystal=Gloss(false,
            (0,"FFFFFF"),(.42,"FEEDFF"),(.48,"F4C5FF"),(.53,"C080FC"),(1,"F9D5FF"));
        internal static readonly IBrush Gleam=Gloss(true,
            (0,"00FFFFFF"),(.18,"8FFFFFFF"),(.5,"FCFFFFFF"),(.82,"8FFFFFFF"),(1,"00FFFFFF"));
        internal static readonly IBrush Reflex=Gloss(false,
            (0,"00FFFFFF"),(.2,"81FFFFFF"),(.49,"26FFFFFF"),(.52,"240F0934"),(1,"00FFFFFF"));
        internal static readonly IBrush Action=Gloss(false,
            (0,"FFF2FF"),(.23,"FFAEF2"),(.5,"F861BC"),(.56,"B62188"),(1,"FF75CC"));
        internal static readonly IBrush Lens=Gloss(false,
            (0,"EFFFFFFF"),(.42,"83FFFFFF"),(.49,"DEFFFFFF"),(.54,"4E641065"),(1,"7BFFFFFF"));
        internal static readonly Geometry Jewel=Geometry.Parse("M0 50 L50 0 L100 50 L50 100 Z");
        internal static readonly Geometry Bevel=Geometry.Parse("M0 50 L18 0 L82 0 L100 50 L82 100 L18 100 Z");
    }

    // Use the same native site for painting, hit testing and export.
    internal static Rect ActionBox(SightPlane p,InkPath owner,long tick){
        var nodes=owner.Nodes;
        if(nodes.Length==1)return InkBox(p,owner.Pen,nodes[0]);
        if(owner.Pen=="line"){
            var site=owner.ActionPoint(tick);
            double scale=p.Scale(tick),height=p.AirHeight(scale);
            var center=p.Project(tick,site.AxisX,site.HeightZ);
            double size=scale*p.Across/16*site.Width;
            return new Rect(center.X-size*.5,center.Y-height,size,height);
        }
        int end=CornerR5.End(nodes,tick);
        var v=Slice(p,nodes[end-1],SampleEndR7(owner,end),tick,true);
        double h=p.AirHeight(v.Z);
        return new Rect(v.L,v.Y-h,Math.Max(1,v.R-v.L),h);
    }
    internal static void PaintAction(DrawingContext g,SightPlane p,InkPath owner,long tick,bool picked){
        if(p.Passed(tick)||tick>p.Far)return;
        var slot=ActionBox(p,owner,tick);
        var box=slot.Deflate(Math.Min(1.35,Math.Min(slot.Width*.05,slot.Height*.08)));
        double pitch=p.Scale(tick)*p.Across/16;
        int width=Math.Clamp((int)Math.Round(slot.Width/pitch),1,16);
        PaintActionFace815(g,box,width,"ahact");
        if(picked)g.DrawRectangle(null,Outline,slot.Inflate(1.1),2,2);
    }
    static bool PaintActionFace815(DrawingContext g,Rect box,int width,string? family){
        if(box.Width<=0||box.Height<=0)return false;
        // Draw a continuous face across the editable width. Some legacy
        // sprites include opaque padding that looks like separate blue keys.
        double round=Math.Min(box.Width*.16,box.Height*.27);
        g.DrawRectangle(AirFaces815.Action,AirFaces815.Frame,box,round,round);
        if(box.Width<8||box.Height<5)return true;
        double w=box.Width,h=box.Height;
        Box(g,AirFaces815.Reflex,null,box.X+w*.075,box.Y+h*.08,w*.85,h*.84,h*.12);
        Box(g,AirFaces815.Gleam,null,box.X+w*.08,box.Y+h*.21,w*.84,Math.Max(.72,h*.047));
        if(h>=9&&w>=14){
            double span=Math.Min(w*.48,h*1.55);
            using var surface=g.PushTransform(new Matrix(span*.01,0,0,h*.006,
                box.Center.X-span*.5,box.Y+h*.2));
            g.DrawGeometry(AirFaces815.Lens,null,AirFaces815.Bevel);
        }
        return true;
    }
    static void PaintCrush(DrawingContext g,Rect box){
        double w=box.Width,h=box.Height;
        if(w<=0||h<=0)return;
        double corner=Math.Min(2.6,Math.Min(h*.2,w*.17));
        g.DrawRectangle(AirFaces815.Crush,AirFaces815.Frame,box,corner,corner);
        if(w<8||h<4)return;
        Box(g,AirFaces815.Gleam,null,box.X,box.Center.Y-h*.035,w,Math.Max(.82,h*.07));
        if(h>=9){
            Box(g,AirFaces815.Gleam,null,box.X,box.Y+h*.19,w,Math.Max(.65,h*.045));
            Box(g,AirFaces815.Gleam,null,box.X,box.Y+h*.78,w,Math.Max(.65,h*.045));
        }
        double size=Math.Min(h*.77,w*.58);
        using var surface=g.PushTransform(new Matrix(size*.01,0,0,size*.01,
            box.Center.X-size*.5,box.Center.Y-size*.5));
        g.DrawGeometry(AirFaces815.Crystal,null,AirFaces815.Jewel);
    }
    void PaintActions(DrawingContext g,SightPlane p,InkPath owner,bool picked,ref int count,ref int elevated,ref int selected){
        if(owner.Actions is not {Length:>0} actions)return;
        int pos=Array.BinarySearch(actions,(long)Math.Ceiling(p.PaintStart));
        if(pos<0)pos=~pos;
        for(;pos<actions.Length&&actions[pos]<=p.Far;pos++){
            long tick=actions[pos];
            bool chosen=picked||Editing&&!HideSelection&&(MarkedAction==(owner.Id,tick)||ActionsR7.Contains((owner.Id,tick)));
            if(p.Passed(tick))continue;
            PaintAction(g,p,owner,tick,chosen);
            // The action replaces a coinciding endpoint's face and sound.
            if(!owner.HasNode(tick)){count++;elevated++;if(picked)selected++;}
            if(!picked&&chosen)selected++;
        }
    }
}
