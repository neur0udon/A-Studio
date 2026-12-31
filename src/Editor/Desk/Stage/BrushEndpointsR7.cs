namespace AStudio;

internal sealed partial class DesktopWindow {
    // Preserve the original defaults: Crush hits at both ends, no automatic
    // Action on green lines. These settings belong to brushes, not the score.
    int nodeFlagsR7=3;
    static int NodeMaskR7(string pen,bool tail)=>(pen,tail) switch{
        ("crush",false)=>1,("crush",true)=>2,("line",true)=>4,("airhold",true)=>8,_=>0
    };
    bool HasEndR7(string pen,bool tail)=>(nodeFlagsR7&NodeMaskR7(pen,tail))!=0;
    InkPath NewPointsR7(InkPath path){
        int firstNew=trail?.Id==path.Id?trail.Nodes.Length:0;
        int last=path.Nodes.Length-1;
        if(last<firstNew)return path;
        if(path.Pen=="crush"){
            bool head=firstNew==0&&path.Nodes[0].Guide==HasEndR7("crush",false);
            bool tail=last>0&&path.Nodes[last].Guide==HasEndR7("crush",true);
            if(!head&&!tail)return path;
            // An existing point can belong to undo history or to a resumed line.
            var nodes=(PenNode[])path.Nodes.Clone();
            if(head)nodes[0]=nodes[0] with{Guide=!HasEndR7("crush",false)};
            if(tail)nodes[last]=nodes[last] with{Guide=!HasEndR7("crush",true)};
            return path with{Nodes=nodes};
        }else if(path.Pen is "line" or "airhold" && last>0 && path.Last>path.First &&
                HasEndR7(path.Pen,true)&&!(path.Actions?.Contains(path.Last)??false)){
            return path.WithHits81([..SkyChange109.Hits(path),path.Last]);
        }
        return path;
    }
}
