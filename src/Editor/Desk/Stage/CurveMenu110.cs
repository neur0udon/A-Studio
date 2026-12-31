using Avalonia;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // A curve stays continuous between its authored vertices. Only hits snap.
    static void PreviewBend110(DrawingContext g,SkyMenu109 menu,string id){
        var v=menu.Spot.Path;
        if(v.Pen!="line"||id.Length!=6||!id.StartsWith("curve",StringComparison.Ordinal))return;
        int kind=id[5]-'0',end=menu.Spot.End;
        if(!PenCurve.Valid813(v.Pen,kind)||PenCurve.AirKind(v.Nodes[end])==kind)return;
        var p=menu.Plane;
        long from=v.Nodes[end-1].Tick,to=v.Nodes[end].Tick;
        if(to<p.Start||from>p.Far)return;
        var alternate=SkyChange109.Bend(v,end,kind);
        double a=Math.Max(p.Start,from),b=Math.Min(p.Far,to);
        Point previous=default;
        for(int j=0;j<=48;j++){
            long tick=(long)Math.Round(a+(b-a)*j/48);
            var site=AirSite110.On(alternate,tick);
            var point=p.Project(tick,site.Left!.Value,site.Z!.Value);
            if(j>0)g.DrawLine(SkyPin109,previous,point);
            previous=point;
        }
    }
}
