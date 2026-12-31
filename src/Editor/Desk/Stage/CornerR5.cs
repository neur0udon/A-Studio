namespace AStudio;

// Air geometry is ordered, even when time stands still. The incoming side
// ends at the first point of a beat, the outgoing side starts at its last
// point. An Action owns a time, so it follows the outgoing point by default.
internal static class CornerR5 {
    internal static bool Spatial(string pen)=>pen is "line" or "crush";
    internal static bool Follows(string pen,long previous,long next)=>
        next>previous||next==previous&&Spatial(pen);
    internal static string OrderHint(string pen)=>Spatial(pen)?
        "可以选同一拍或之后的拍点。右键或 Enter 收笔。":
        pen=="slide"?"地面 Slide 的下一点至少晚 1 t。右键或 Enter 收笔。":
        "请在上一点之后选择下一拍。右键或 Enter 收笔。";

    // First point after tick, or last exact point for a simultaneous stack.
    internal static int End(PenNode[] nodes,double tick){
        if(nodes.Length<2)return 0;
        int lo=0,hi=nodes.Length;
        while(lo<hi){
            int mid=lo+(hi-lo)/2;
            if(nodes[mid].Tick<=tick)lo=mid+1;else hi=mid;
        }
        if(lo>0&&nodes[lo-1].Tick==tick)lo--;
        return Math.Clamp(lo,1,nodes.Length-1);
    }
    internal static bool LastAt(PenNode[] nodes,int index)=>
        index==nodes.Length-1||nodes[index+1].Tick!=nodes[index].Tick;
    internal static double Ratio(PenNode a,PenNode b,double tick)=>
        a.Tick==b.Tick?1:Math.Clamp((tick-a.Tick)/(b.Tick-a.Tick),0,1);
}
