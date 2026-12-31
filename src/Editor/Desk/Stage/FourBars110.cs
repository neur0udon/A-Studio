using Avalonia;
using Avalonia.Media;
using System.Globalization;

namespace AStudio;

// The left edge follows elapsed musical time. During a partial bar the
// first and seventeenth bars together occupy exactly one visual cell.
// The sixteen cells have equal visual width across meter changes.
internal readonly partial record struct DeskOverviewScale {
    internal const int MeasureCount110=16;
    internal long FirstBar110 {get;init;}
    ImmutableArray<long> Edges110 {get;init;}
    internal bool Local110=>!Edges110.IsDefaultOrEmpty;
    internal long Edge110(int i)=>Edges110[i];
    internal double OffsetR5 {get;init;}
    internal int CellsR5=>MeasureCount110+(OffsetR5>0?1:0);
    internal int CellR5(double tick)=>Math.Min(CellsR5-1,(int)BarMapR5.Local(Edges110,tick));
    internal double Fraction110(double tick)=>Local110?
        BarMapR5.Fraction(Edges110,OffsetR5,tick):Math.Clamp(tick,0,End)/End;
    internal double ToX(double tick)=>Left+Span*Fraction110(tick);
    internal double RawTick110(double x){
        var fraction=Math.Clamp((x-Left)/Span,0,1);
        return Local110?Math.Min(End,BarMapR5.Raw(Edges110,OffsetR5,fraction)):fraction*End;
    }
    internal double VisibleR5(double f)=>BarMapR5.Raw(Edges110,OffsetR5,f);
    internal long ToTick(double x)=>(long)Math.Round(RawTick110(x),MidpointRounding.AwayFromZero);
    internal static long EdgeForBar110(MeterOrigins meters,long bar){
        int lo=0,hi=meters.Marks.Length;
        while(lo+1<hi){
            int i=lo+(hi-lo)/2;
            if(meters.Marks[i].Bar<=bar)lo=i;else hi=i;
        }
        var m=meters.Marks[lo];
        return meters.Start[lo].Mark((bar-m.Bar)*m.Top,m.Bottom);
    }
    internal static long BarAt110(MeterOrigins meters,double tick){
        var m=meters.Marks[meters.At(tick)];
        long b=Math.Max(0,m.Bar+(long)Math.Floor((tick-m.Tick)/m.Length));
        // The rendered chart uses the rounded tick, including when a
        // fractional bar boundary is on either side of a meter change.
        if(b>0&&EdgeForBar110(meters,b)>tick)b--;
        if(EdgeForBar110(meters,b+1)<=tick)b++;
        return b;
    }
    internal DeskOverviewScale Follow110(MeterOrigins meters,double tick,DeskOverviewScale previous){
        long current=BarAt110(meters,tick);
        long last=BarAt110(meters,Math.Max(0,End-1));
        long limit=Math.Max(0,last+1-MeasureCount110);
        const int history=MeasureCount110/4;
        long first=Math.Clamp(current-history,0,limit);
        var edges=previous.Edges110;
        if(!previous.Local110||previous.FirstBar110!=first){
            var rows=ImmutableArray.CreateBuilder<long>(MeasureCount110+2);
            for(int i=0;i<rows.Capacity;i++)rows.Add(EdgeForBar110(meters,first+i));
            edges=rows.MoveToImmutable();
        }
        double phase=current>=history&&first<limit?
            BeatPhaseR5.At(tick,edges[history],edges[history+1]):0;
        return this with{FirstBar110=first,Edges110=edges,OffsetR5=phase};
    }
}

internal sealed partial class DeskOverview {
    const int SlotCount110=DeskOverviewScale.MeasureCount110;
    readonly record struct OverviewHit110(long Tick,int Color);
    OverviewHit110[] hits110=[];
    double[] binXR6=[];
    static readonly IBrush BarActive110=Ink("#153036"),Beyond110=Ink("#AD09101C"),
        Tally110=Ink("#AEC7DC");
    static readonly Pen Boundary110=new(Ink("#566D85"),1.1),Beat110=new(Ink("#384D60"),1);
    void Index110(){
        var events=new List<OverviewHit110>(session.Doc.View.Items.Length);
        foreach(var item in session.Doc.View.Items){
            int color=item.Reference?.Short.Type switch {2=>1,3=>2,4=>3,1=>4,7=>5,_=>0};
            events.Add(new(item.Tick,color));
        }
        foreach(var v in Paths)foreach(long t in v.EventTicks())
            events.Add(new(t,v.Sky?5:v.Pen=="slide"?3:1));
        hits110=events.ToArray();
        Array.Sort(hits110,static (a,b)=>a.Tick.CompareTo(b.Tick));
        last=hits110.Length==0?0:hits110[^1].Tick;
    }
    int FirstHit110(long from){
        int lo=0,hi=hits110.Length;
        while(lo<hi){
            int i=lo+(hi-lo)/2;
            if(hits110[i].Tick<from)lo=i+1;else hi=i;
        }
        return lo;
    }
    void Window110(DeskOverviewScale map){
        int columns=Math.Clamp((int)(map.Span/3),1,4096);
        if(bins.Length!=columns){
            bins=new (int Count,int Color)[columns];
            binXR6=new double[columns];
        }
        else Array.Clear(bins);
        // The window is half open except for the end of the song. The small
        // tolerance removes floating point error at exact integer boundaries.
        long start=map.Local110?(long)Math.Ceiling(map.VisibleR5(0)-1e-6):0;
        double edge=map.Local110?map.VisibleR5(1):map.End;
        long stop=edge<map.End-1e-6?(long)Math.Ceiling(edge-1e-6):map.End+1;
        for(int i=FirstHit110(start);i<hits110.Length;i++){
            var n=hits110[i];
            if(n.Tick>=stop)break;
            double fraction=map.Fraction110(n.Tick);
            int bin=(int)Math.Round((columns-1)*fraction);
            // Density bins still combine crowded hits. Keep the actual
            // centre rather than jumping from one three-DIP column to another.
            double x=map.Left+map.Span*fraction;
            int count=bins[bin].Count;
            binXR6[bin]=count==0?x:binXR6[bin]+(x-binXR6[bin])/(count+1);
            bins[bin]=(count+1,Math.Max(bins[bin].Color,n.Color));
        }
        if(map.Local110){
            // Beat lines stay on absolute ticks. Reuse them between steps
            // until the integer bar range, meter data or width changes.
            if(cached.Local110&&cached.FirstBar110==map.FirstBar110&&cached.Width==map.Width&&
                cached.CellsR5==map.CellsR5&&revision==session.Doc.View.Key)return;
            var lines=new List<GridMark>();
            for(int i=0;i<map.CellsR5;i++){
                long a=map.Edge110(i),b=Math.Min(map.Edge110(i+1),DeskMotion.Limit);
                if(b<=a)break;
                foreach(var m in grid81.Lines(a,b,map.Span/SlotCount110,1))if(m.Tick<b)lines.Add(m);
            }
            marks=lines.ToArray();
        }else marks=grid81.Lines(0,map.End,map.Span,1).ToArray();
    }
    void PaintBands110(DrawingContext dc,DeskOverviewScale map,double y,double b){
        int active=map.CellR5(VisualOrigin);
        double x=map.ToX(map.Edge110(active));
        dc.DrawRectangle(BarActive110,null,new Rect(x,0,map.ToX(map.Edge110(active+1))-x,b));
        foreach(var m in marks){
            if(m.IsBar)continue;
            double at=map.ToX(m.Tick);
            if(at>map.Left&&at<map.Right)dc.DrawLine(Beat110,new Point(at,y+3),new Point(at,b));
        }
        for(int k=0;k<=map.CellsR5;k++){
            double left=map.Left+(k-map.OffsetR5)*map.Span/SlotCount110;
            if(left>=map.Left&&left<=map.Right)dc.DrawLine(Boundary110,new Point(left,3),new Point(left,b));
        }
        if(map.End<map.VisibleR5(1)){
            double end=map.ToX(map.End);
            dc.DrawRectangle(Beyond110,null,new Rect(end,0,map.Right-end,b));
        }
    }
    void PaintLabels110(DrawingContext dc,DeskOverviewScale map,long? hoverTick){
        int active=map.CellR5(VisualOrigin);
        int hovered=hoverTick is long tick?map.CellR5(tick):-1;
        // Clip partial bars at the viewport instead of pinning their text
        // to the edge and dropping it when the visible fragment gets narrow.
        double width=map.Span/SlotCount110;
        using var clip=dc.PushClip(new Rect(map.Left,0,map.Span,18));
        for(int k=0;k<map.CellsR5;k++){
            double x=map.Left+(k-map.OffsetR5)*width;
            var text=Caption("#"+(map.FirstBar110+k+1).ToString("000",CultureInfo.InvariantCulture),
                k==active?Mint:map.Edge110(k)>=map.End?Muted:Tally110);
            if(text.Width+4<width)text.Draw(dc,new Point(x+Math.Min(7,(width-text.Width)*.5),1));
            long time=hovered==k?hoverTick!.Value:map.Edge110(k);
            var stamp=Caption(time.ToString("N0",CultureInfo.InvariantCulture)+" t",hovered==k?Mint:Muted);
            if(stamp.Width+text.Width+28<width)stamp.Draw(dc,new Point(x+width-stamp.Width-8,1));
        }
    }
}
