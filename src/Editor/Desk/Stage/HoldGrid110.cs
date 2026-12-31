using System;
using Avalonia;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // Use the exact candidate already snapped by the brush or drag. A
    // cached readout may survive an off-grid move, but its plane must not.
    PenNode? AirHoldGrid110(){
        if(Rolling||RoadWheel||sliceTick!=null||sliceEdit!=null)return null;
        if(coords110 is {Path.Pen:"airhold"} edit){
            int at=coordInput110!=null&&Array.IndexOf(values110,coordInput110)>=4?4:0;
            var n=at==4&&edit.B is {} end?end:edit.A;
            if(!long.TryParse(values110[at]?.Text,out long time)||time<0||time>DeskMotion.Limit)return null;
            if(road.WidthPath110 is {Pen:"airhold"} preview&&preview.Id==edit.Path.Id)
                return preview.Nodes[0] with{Tick=time};
            if(edit.Action!=null)return n with{Tick=time};
            if(!double.TryParse(values110[at+1]?.Text,System.Globalization.NumberStyles.AllowDecimalPoint,
                   System.Globalization.CultureInfo.InvariantCulture,out double center)||
               !int.TryParse(values110[at+2]?.Text,out int width))return null;
            if(center==n.AxisX&&width==n.Width)return n with{Tick=time};
            if(!MargreteGrid.TrySpan(center-width*.5,width,out int left))return null;
            return n.WithLaneR6(left,width) with{Tick=time};
        }
        if(skyMenu109 is {Spot.Path.Pen:"airhold"} menu&&LiveSky109(menu))
            return (road.WidthPath110??menu.Spot.Path).Nodes[0] with{Tick=menu.Spot.Tick};
        if(widthMenu110 is {Path.Pen:"airhold"} panel&&WidthLive110(panel))
            return (road.WidthPath110??panel.Path).Nodes[Math.Max(0,panel.Node)];
        if(pathBlock!=null)return null;
        if(pathGrip is {Shape.Pen:"airhold"} grip){
            var hold=proposal??grip.Shape;
            if(grip.ActionTick is long act)
                return hold.Nodes[0] with{Tick=actionTip??act+hold.First-grip.Shape.First};
            return hold.Nodes[Math.Max(0,grip.Node)];
        }
        if(ChoosingBeatR3&&beatHint!=null)return null;
        if(roadTool=="airhold"&&proposal?.Pen=="airhold")return tip;
        return FixedFaceR2();
    }
}

internal sealed partial class PreviewSurface {
    internal Func<PenNode?>? HoldGridState110;
    internal PenNode? HoldGridFocus110;

    void DrawHoldGrid110(DrawingContext g,SightPlane p){
        HoldGridFocus110=null;
        if(!Editing||HideSelection||PickingHeight||!Air||!ShowLines||SectionCount110!=0||
           HoldGridState110?.Invoke() is not {} n||n.Tick<p.Start||n.Tick>p.Far)return;
        DrawFixedSectionR3(g,p,n);
    }
    internal void DrawFixedSectionR3(DrawingContext g,SightPlane p,PenNode n){
        // Hold keeps a fixed 16-lane, Z0..8 section even when the editable
        // X/Z axes for Air Slide include fractional or off-track positions.
        long t=n.Tick;
        var tl=p.Project(t,0,8);var br=p.Project(t,16);
        var rect=new Rect(tl,br);
        HoldGridFocus110=n;
        SectionTick110=t;SectionBounds110=rect;SectionCount110++;
        g.DrawRectangle(SliceTint,null,rect);
        if(ShowLines)foreach(double x in DefaultX813){
            if(x==0||x==16)continue;
            SectionLines110++;
            g.DrawLine(SectionPen813(x),p.Project(t,x),p.Project(t,x,8));
        }
        double prior=br.Y;
        if(ShowLines)for(int z=1;z<8;z++){
            var l=p.Project(t,0,z);
            if(prior-l.Y<4||l.Y-tl.Y<1)continue;
            SectionLines110++;
            g.DrawLine(z==4?SliceMajor:SliceMinor,l,p.Project(t,16,z));
            prior=l.Y;
        }
        var axis=p.Project(t,n.AxisX,n.HeightZ);
        g.DrawRectangle(null,SliceEdge,rect);
        g.DrawLine(SliceFocus,p.Project(t,0),br);
        g.DrawLine(SliceFocus,axis,p.Project(t,n.AxisX));
        g.DrawLine(SliceFocus,tl,p.Project(t,16,8));
        g.DrawEllipse(Mint,SliceActive,axis,3,3);
    }
}
