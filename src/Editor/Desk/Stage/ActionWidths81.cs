namespace AStudio;

internal static class ActionWidths81 {
    internal static int ExactActionWidth(this InkPath path,long tick){
        if(path.ActionWidths81 is not {} widths||path.Actions is not {} hits)return 0;
        int index=Array.BinarySearch(hits,tick);
        return (uint)index<(uint)widths.Length?widths[index]:0;
    }
    internal static int HitWidth813(this InkPath path,PenNode site){
        if(path.Pen!="line")return path.Nodes[0].Width;
        int fixedWidth=path.ExactActionWidth(site.Tick);
        if(fixedWidth>0)return fixedWidth;
        return MargreteGrid.TryCentre(site.AxisX,site.NativeWidthR8,out _,out var width)?width:site.AxisX%1==0?2:1;
    }
    internal static int ActionWidth(this InkPath path,long tick)=>
        path.HitWidth813(MargreteCurve.HitPoint813(path,tick));
    internal static PenNode ActionPoint(this InkPath owner,long tick){
        var site=MargreteCurve.HitPoint813(owner,tick);
        if(owner.Pen!="line")return site;
        int width=owner.HitWidth813(site);
        return new PenNode(tick,0,width){Z=site.Z}.AtCenter(site.AxisX,width);
    }
    // Insertions, deletions and tick changes can alter index order. Match
    // survivors by time, and explicitly carry the one moving hit.
    internal static InkPath WithHits81(this InkPath path,long[] times,long? from=null,long? to=null,int? width=null){
        if(path.Pen!="line"||path.ActionWidths81==null&&width==null)
            return path with{Actions=times};
        var sizes=new int[times.Length];
        for(int i=0;i<times.Length;i++){
            long t=times[i];
            sizes[i]=t==to?width??path.ExactActionWidth(from??t):path.ExactActionWidth(t);
        }
        return path with{Actions=times,ActionWidths81=sizes.Any(w=>w!=0)?sizes:null};
    }
}
