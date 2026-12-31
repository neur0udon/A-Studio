namespace AStudio;

// The chart and history retain their native left edge. Editors and previews
// exchange centres, including half lanes for odd widths. Never turn an invalid
// coordinate into a different valid one when committing a text field.
internal static class Center813 {
    internal sealed class Invalid(int field,string message):FormatException(message){
        internal int Field{get;}=field;
    }
    static string N(double v)=>AirUnits110.Number(v);
    static string Choices(double value,double min,double max,double step){
        double site=Math.Clamp(value,min,max);
        double a=min+step*Math.Floor((site-min)/step);
        double b=min+step*Math.Ceiling((site-min)/step);
        return a==b?N(a):N(a)+" 或 "+N(b);
    }
    internal static string? Problem(double center,int width){
        if(width is <0 or >16)return $"不支持键宽 {width}。可填 1 到 16 的整数。";
        double edge=center-width*.5;
        if(!double.IsFinite(center)||Math.Abs(center)>1024)return $"不支持中心 X {N(center)}。";
        if(width==0)return center*2==Math.Truncate(center*2)?null:
            $"不支持中心 X {N(center)}。可填 {Choices(center,-1024,1024,.5)}。";
        if(edge==Math.Truncate(edge))return null;
        return $"键宽 {width} 不支持中心 X {N(center)}。可填 {Choices(center,-1024+(width%2)*.5,1024-(width%2)*.5,1)}。";
    }
    internal static string? HeightProblem(double z)=>double.IsFinite(z)&&Math.Abs(z)<=512&&Math.Round(z,6)==z?null:
        $"不支持高度 Z {N(z)}。高度最多保留 6 位小数。";
    internal static string? WidthProblem(double center,int width){
        if(Problem(center,width)==null)return null;
        var allowed=Enumerable.Range(1,16).Where(w=>Problem(center,w)==null).ToArray();
        if(allowed.Length==0)return $"中心 X {N(center)} 不支持键宽 {width}。请先调整绑定线。";
        return $"中心 X {N(center)} 不支持键宽 {width}。可填 {Choices(width,allowed[0],allowed[^1],2)}。";
    }
    internal static string? Review(PenNode n,bool sky)=>Problem(n.AxisX,n.Width)??(sky?HeightProblem(n.HeightZ):null);
    // A change to one segment can move the centre of a fixed-width hit far
    // away from the edited vertex. Use the same sampled site as the exporter.
    internal static string? ActionChange(InkPath before,long from,InkPath after,long to){
        var site=after.ActionPoint(to);
        if(Review(site,true)==null)return null;
        var old=before.ActionPoint(from);
        if(Problem(site.AxisX,site.Width)!=null&&Problem(old.AxisX,old.Width)==null)
            return $"Action · {to} t · {WidthProblem(site.AxisX,site.Width)}";
        if(HeightProblem(site.HeightZ) is {} height&&HeightProblem(old.HeightZ)==null)
            return $"Action · {to} t · {height}";
        return null;
    }
    // Geometry edits and whole-path shifts preserve hit order. Moving a
    // single hit across its neighbours uses ActionChange with explicit times.
    // Old projects can contain off-grid keys. Leave those entries editable.
    internal static string? PathChange(InkPath before,InkPath after){
        if(before.Nodes.Length==after.Nodes.Length){
            for(int i=0;i<after.Nodes.Length;i++){
                var a=before.Nodes[i];var b=after.Nodes[i];
                if((a.AxisX!=b.AxisX||a.Width!=b.Width)&&Problem(b.AxisX,b.Width) is {} x&&Problem(a.AxisX,a.Width)==null)
                    return x;
                if(after.Sky&&a.HeightZ!=b.HeightZ&&HeightProblem(b.HeightZ) is {} z&&HeightProblem(a.HeightZ)==null)
                    return z;
            }
        }
        if(after.Pen!="line"||after.ActionWidths81 is not {} widths||
            before.Actions is not {} prior||after.Actions is not {} hits)return null;
        for(int i=0;i<widths.Length;i++){
            if(widths[i]==0)continue;
            long from=prior.Length==hits.Length?prior[i]:hits[i];
            if(ActionChange(before,from,after,hits[i]) is {} issue)return issue;
        }
        return null;
    }
    internal static int Width(string? raw){
        if(!int.TryParse(raw?.Trim(),System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,
            out var w)||w is <1 or >16)throw new Invalid(2,$"不支持键宽「{raw}」。可填 1 到 16 的整数。");
        return w;
    }
    internal static void Check(PenNode from,double center,int width,double z,bool free,bool placing,GridBounds91 grid){
        bool moved=Math.Abs(center-from.AxisX)>1e-8;
        if((placing||moved||width!=from.Width)&&grid.X(center,width) is {} issue)
            throw new Invalid(1,issue);
        if(free&&(placing||Math.Abs(z-from.HeightZ)>1e-8)&&grid.Z(z) is {} height)
            throw new Invalid(3,height);
    }
}

// Editable bounds belong to the view, never to a saved document. A narrower
// grid must neither rewrite a loaded chart nor prevent a time-only correction.
internal readonly record struct GridBounds91(double Left,double Right,double Bottom,double Top){
    static string N(double v)=>AirUnits110.Number(v);
    internal string? X(double center,int width){
        var (lo,hi)=SkyAxis108.Centres(Left,Right,width);
        if(hi<lo)return $"键宽 {width} 超出 X 范围 {N(Left)} 至 {N(Right)}，请减小键宽或扩大网格。";
        if(center<lo||center>hi)return $"中心 X {N(center)} 超出可用范围 {N(lo)} 至 {N(hi)}。";
        return Center813.Problem(center,width);
    }
    internal string? Z(double z)=>z<Bottom||z>Top?$"高度 Z {N(z)} 超出网格范围 {N(Bottom)} 至 {N(Top)}。":Center813.HeightProblem(z);
    internal string? Moved(PenNode? old,PenNode next,bool sky){
        if((old?.AxisX!=next.AxisX||old?.Width!=next.Width)&&X(next.AxisX,next.Width) is {} issue)return issue;
        return sky&&old?.HeightZ!=next.HeightZ?Z(next.HeightZ):null;
    }
    internal string? Change(InkPath? before,InkPath next){
        bool sky=next.Pen is "line" or "crush";
        for(int i=0;i<next.Nodes.Length;i++){
            var n=next.Nodes[i];
            PenNode? from=before!=null&&i<before.Nodes.Length?before.Nodes[i]:null;
            if(from==n)continue;
            if(before!=null&&before.Nodes.Length!=next.Nodes.Length&&i>0&&i<=before.Nodes.Length&&before.Nodes[i-1]==n)continue;
            if(Moved(from,n,sky) is {} issue)return issue;
        }
        if(next.Pen=="line"&&next.Actions is {} hits){
            foreach(long tick in hits){
                PenNode? prior=before?.Actions is {} oldHits&&Array.BinarySearch(oldHits,tick)>=0?before.ActionPoint(tick):null;
                var site=next.ActionPoint(tick);
                if(prior==site)continue;
                if(Moved(prior,site,true) is {} issue)return $"Action · {tick} t · {issue}";
            }
        }
        return null;
    }
}

internal sealed partial class PreviewSurface {
    internal GridBounds91 Grid91=>new(GridLeft108,GridRight108,GridBase108,GridTop108);
}
