using Avalonia;
using Avalonia.Media;
namespace AStudio;

internal sealed partial class PreviewSurface {
    // The moving face and the paused editor use the same fixed panel.
    // Defer until PreviewSurface.LineBright has initialized in the other partial.
    sealed class Lead109 {
        internal static readonly Lead109[] Bands=Enumerable.Range(0,12).Select(k=>new Lead109(1.25+k*.35)).ToArray();
        internal readonly Pen Veil,Rim,Core;
        Lead109(double width){
            Veil=new(AirCoat815.Green.Glow,width*3.2,lineCap:PenLineCap.Round);
            Rim=new(AirCoat815.Green.Edge,width*1.85,lineCap:PenLineCap.Round);
            Core=new(LineBright,width,lineCap:PenLineCap.Round);
        }
    }
    internal static void JoinedArrow109(DrawingContext g,SightPlane p,AirDiagonal a,Point top,double tick){
        // Paint over the opaque texture. The rail stays attached while the
        // chevron floats, and ends in the wake above the ground key.
        if(p.Passed(tick)||tick>p.Far||a.Length<=1)return;
        double h=a.Up?.84:.63;
        var entry=new Point(a.Axis+a.Lean*(1-h),a.Top+a.Length*h);
        int depth=Math.Clamp((int)Math.Round(11*p.Scale(tick)),0,11);
        var ink=Lead109.Bands[depth];
        if(Math.Abs(a.Lean)<1){
            g.DrawLine(ink.Veil,top,entry);
            g.DrawLine(ink.Rim,top,entry);
            g.DrawLine(ink.Core,top,entry);
            return;
        }
        // A single continuous curve keeps the translucent edges even as the
        // attached arrow tilts. Its centre and both anchors stay fixed.
        var control=new Point(a.Axis+a.Lean,top.Y);
        var body=new StreamGeometry();
        using(var curve=body.Open()){
            curve.BeginFigure(top,false);
            curve.QuadraticBezierTo(control,entry);
            curve.EndFigure(false);
        }
        g.DrawGeometry(null,ink.Veil,body);
        g.DrawGeometry(null,ink.Rim,body);
        g.DrawGeometry(null,ink.Core,body);
    }
}
