using M11;
namespace AStudio;

// Navigation stops at every physical or control point. The audio cursor
// shares its time index but ignores handles and already voiced arrow heads.
internal sealed partial class PerspectiveData {
    internal int[] ExtraVoices109{get;private set;}=[];
    internal HashSet<Guid> Coupled109{get;}=new();
    internal HashSet<(long Tick,double X,double Width)> AirStarts109{get;}=new();
    void Voices109(Func<int,double>? laneX=null){
        Coupled109.Clear();AirStarts109.Clear();
        if(Chart!=null)foreach(var edge in Chart.Spans){
            var firstPoint=edge.Start;
            if(firstPoint.Kind==Kind.AirSlide&&firstPoint.Role=="BG")
                AirStarts109.Add(((long)firstPoint.Tick,AirHeads110.KeyX(firstPoint.X),firstPoint.Width));
        }
        ExtraVoices109=ExtraCounts;
        if(!Paths.Any(v=>v.Pen is "line" or "airhold" or "slide" or "crush"||
            v.Pen=="hold"&&v.SharedHead813))return;
        void Silent(long tick){
            int pos=Array.BinarySearch(ExtraTicks,tick);
            if(pos<0||ExtraVoices109[pos]<=0)return;
            if(ReferenceEquals(ExtraCounts,ExtraVoices109))ExtraVoices109=(int[])ExtraCounts.Clone();
            ExtraVoices109[pos]--;
        }
        AirHeads110.Resolve(Chart,Paths,joined:(v,x,width)=>{
            Coupled109.Add(v.Id);AirStarts109.Add((v.First,x,width));
        },laneX:laneX);
        foreach(var v in Paths){
            if(v.Pen is "slide" or "crush"){
                // Periodic hits have their own cursor. The geometry remains
                // available for navigation without adding a voice at bends.
                foreach(var node in v.Nodes)if(node.Guide||v.CrushInterval!=null)Silent(node.Tick);
                continue;
            }
            if(v.Pen=="hold"&&v.SharedHead813)Silent(v.First);
            if(v.Pen is not ("line" or "airhold"))continue;
            // EventTicks counts each geometric point. An Action contributes
            // only one sound, even at a corner with multiple simultaneous points.
            if(v.Pen=="line"||v.SharedHead813||Coupled109.Contains(v.Id))Silent(v.First);
            var actions=SkyChange109.Hits(v);
            for(int k=1;k<v.Nodes.Length;k++){
                long time=v.Nodes[k].Tick;
                if(!CornerR5.LastAt(v.Nodes,k)||Array.BinarySearch(actions,time)<0)Silent(time);
            }
        }
    }
}
