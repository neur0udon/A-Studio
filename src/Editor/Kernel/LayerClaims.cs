namespace ShortLab.Core.Editing;

// Bits 0..15 are ground and 16..31 are authored AIR UC. Opaque rows occupy
// both. Historical overlaps among ground notes keep their old protection.
internal sealed class LaneClaims(bool stack=false)
{
    readonly Dictionary<long,int> byTick=[];

    internal static ChartEditException LayerDenied()=>
        new("LAYER_ORIGIN","仅可在空白起稿、其历史及 B、T、G 测试谱中新增 TAP 和 AIR UC。");

    internal static int Mask(int x,int width){
        if((uint)x>=16||width<=0)return 0;
        return ((1<<Math.Min(width,16-x))-1)<<x;
    }
    static int Area(int x,int width,Variant? kind){
        int m=Mask(x,width);
        return kind switch{
            null=>m|(m<<16),
            Variant.AirUC=>m<<16,
            _=>m
        };
    }
    internal static bool Free(ReadOnlySpan<AStudio.Item> rows,int x,int width)=>
        Free(rows,x,width,Variant.ExUp);
    internal static bool Free(ReadOnlySpan<AStudio.Item> rows,int x,int width,Variant kind){
        if((uint)x>=16||width<=0||width>16-x)return false;
        int m=Area(x,width,kind);
        foreach(var row in rows)
            if((m&Area(row.X,row.Width,row.ClaimKind))!=0)return false;
        return true;
    }
    internal static bool[] Protected(Slot[] slots,HashSet<int>? origin){
        if(origin==null)return Overlaps(slots);
        var locked=new bool[slots.Length];
        for(int i=0;i<slots.Length;i++)
            locked[i]=slots[i].Origin!=0&&origin.Contains(slots[i].Origin);
        return locked;
    }
    internal static bool[] Overlaps(Slot[] slots){
        var lanes=new Dictionary<long,(int Used,int Shared)>();
        foreach(var s in slots){
            int area=Area(s.X,s.Width,s.ClaimKind);
            var (used,shared)=lanes.GetValueOrDefault(s.Tick);
            lanes[s.Tick]=(used|area,shared|(used&area));
        }
        var result=new bool[slots.Length];
        for(int i=0;i<slots.Length;i++){
            var s=slots[i];
            result[i]=(lanes[s.Tick].Shared&Area(s.X,s.Width,s.ClaimKind))!=0;
        }
        return result;
    }
    internal void Reserve(Shape n){
        n.Validate();
        if(stack)return;
        Check(n.Tick,n.X,n.Width,"组内目标",n.Kind);
        byTick[n.Tick]=byTick.GetValueOrDefault(n.Tick)|Area(n.X,n.Width,n.Kind);
    }
    internal void Check(long tick,int x,int width,string? location=null,Variant? kind=null){
        if(!byTick.TryGetValue(tick,out int occupied))return;
        int common=occupied&Area(x,width,kind);
        if(common==0)return;
        int first=System.Numerics.BitOperations.TrailingZeroCount(unchecked((uint)common))&15;
        throw new ChartEditException("LANE_OVERLAP",$"tick {tick} · X {first:D2} 与{location??"已有物件"}重叠，请换轨或缩小宽度");
    }
}
