using Site = AStudio.SharedCaps813.Site;

namespace AStudio;

// Projects predating SharedHead813 encoded a continuation by omitting the
// Slide head, or by starting an unmounted AIR rail on a silent rail end.
// Infer only the connections that can be represented without a new onset.
internal static partial class MargreteSeams813 {
    readonly record struct Axis(long Tick,double X){
        internal static Axis Of(PenNode n)=>new(n.Tick,AirHeads110.KeyX(n.AxisX));
    }
    sealed class Anchors {
        internal readonly HashSet<(Axis,int)> Ground=[];
        internal readonly HashSet<Axis> Rooted=[],Rail=[],Busy=[];
        internal readonly Dictionary<Axis,int> Up=[];
        internal readonly HashSet<(Axis,int)> Arrows=[];
        internal void Base(Axis site,int width){
            Ground.Add((site,width));Rooted.Add(site);
        }
        internal void Arrow(Axis site,int width,bool up){
            Rooted.Add(site);Arrows.Add((site,width));
            if(!Up.TryAdd(site,up?width:0))Up[site]=0;
        }
        internal void Start(Axis site){
            if(!Rail.Add(site))Busy.Add(site);
        }
        internal Anchors(InkPath[] paths,MargreteRow[] rows){
            foreach(var n in rows){
                if(n.Axis!=0)continue;
                var site=new Axis(n.Tick,n.X+n.Width*.5);
                if(n.Kind<=4||n.Kind==5&&n.Phase==5||n.Kind==6&&n.Phase is 5 or 6)
                    Base(site,n.Width);
                if(n.Kind==7)Arrow(site,n.Width,n.Direction==2);
                if(n.Kind is 8 or 9&&n.Phase==1){
                    Start(site);Rooted.Add(site);
                }
            }
            foreach(var path in paths){
                var n=path.Nodes[0];var site=Axis.Of(n);
                if(path.Pen=="tap"||path.ExAnchor814)Base(site,n.Width);
                if(path.Pen is "hold" or "slide"){
                    var end=path.Nodes[^1];Base(Axis.Of(end),end.Width);
                }
                if(ArrowGlyph.Valid(path.Pen))
                    Arrow(site,n.Width,path.Pen=="arrow-UC"&&!path.IndependentR8);
                if(path.Pen is "line" or "airhold"&&!path.SharedHead813){
                    Start(site);
                    if(path.Pen=="airhold")Rooted.Add(site);
                }
            }
        }
        internal void ReadPreview(M11.Chart chart,Func<int,double>? laneX,Func<int,string?>? direction){
            for(int i=0;i<chart.Physical.Length;i++){
                var n=chart.Physical[i];
                var site=new Axis((long)n.Tick,AirHeads110.KeyX((laneX?.Invoke(i)??n.X)+n.Width*.5));
                if(n.Kind is M11.Kind.Tap or M11.Kind.ExTap or M11.Kind.Flick or M11.Kind.Damage||
                    AirHeads110.GroundTail(n))Base(site,(int)n.Width);
                if(n.Kind==M11.Kind.Air&&n.Role!="CC")Arrow(site,(int)n.Width,direction?.Invoke(i)=="UC");
                if(n.Kind==M11.Kind.AirSlide&&n.Role=="BG"){
                    Start(site);Rooted.Add(site);
                }
            }
        }
        internal bool Convertible(InkPath hold,out int width){
            var n=hold.Nodes[0];var site=Axis.Of(n);
            // One centred Up on a real base, no competing rail and no base
            // of the Hold's own width. A normal Air Hold stays native.
            width=Up.GetValueOrDefault(site);
            return width>n.Width&&!Busy.Contains(site)&&Ground.Contains((site,width))&&
                !Ground.Contains((site,n.Width))&&SkyChange109.Hits(hold).Length!=0;
        }
    }

    static bool MirrorJoin(InkPath a,InkPath b,InkPath c){
        // Two simultaneous, mirrored glides meet a single vertical rail.
        // Keep both incoming glides. Only one of them can own the Action.
        if(c.Pen!="line"||a.Nodes.Length!=2||b.Nodes.Length!=2||
            SkyChange109.Hits(a).Length!=0||SkyChange109.Hits(b).Length!=0||
            SkyChange109.Hits(c).Length==0||a.First!=b.First||
            a.Nodes[0].AxisX==b.Nodes[0].AxisX||a.Nodes[0].HeightZ!=b.Nodes[0].HeightZ||
            a.Nodes[0].NativeWidthR8!=b.Nodes[0].NativeWidthR8||a.Nodes[1]!=b.Nodes[1])return false;
        double axis=c.Nodes[0].AxisX;
        return AirHeads110.KeyX((a.Nodes[0].AxisX+b.Nodes[0].AxisX)*.5)==axis&&
            c.Nodes.All(n=>n.AxisX==axis&&n.HeightZ==c.Nodes[0].HeightZ);
    }

    static bool HasCandidates(InkPath[] paths)=>paths.Any(p=>p.Pen is "line" or "airhold"||
        p.Pen=="slide"&&(p.Nodes[^1].Guide||p.Nodes[0].Guide&&!p.SharedHead813));

    internal static InkPath[] Reconnect(InkPath[] paths,MargreteRow[] rows,
        Action<long,string,string> notice,Action<long,string,string> converted){
        if(!HasCandidates(paths))return paths;
        return Reconnect(paths,new Anchors(paths,rows),notice,converted);
    }

    // Only the counting pass uses connected rails. The stage still renders,
    // selects and edits the original separate strokes and their original IDs.
    internal static InkPath[] CountingPaths(InkPath[] paths,M11.Chart? chart,Func<int,double>? laneX,
        Func<int,string?>? direction){
        if(!HasCandidates(paths))return paths;
        var anchors=new Anchors(paths,[]);
        if(chart!=null)anchors.ReadPreview(chart,laneX,direction);
        return Reconnect(paths,anchors,null,null,counting:true);
    }

    static InkPath[] Reconnect(InkPath[] paths,Anchors anchors,
        Action<long,string,string>? notice,Action<long,string,string>? converted,bool counting=false){
        var heads=new Dictionary<Site,List<int>>();
        var tails=new Dictionary<Site,List<int>>();
        var restarts=new Dictionary<Site,int>();
        InkPath[]? changed=null;
        static void Put(Dictionary<Site,List<int>> table,Site site,int id){
            if(!table.TryGetValue(site,out var list))table[site]=list=[];
            list.Add(id);
        }
        for(int i=0;i<paths.Length;i++){
            var p=paths[i];
            if(p.First>=p.Last||p.SharedHead813&&p.Pen!="slide")continue;
            if(p.Pen=="airhold"&&anchors.Convertible(p,out int width)){
                var line=SkyChange109.Switch(p);
                line.Nodes[0]=line.Nodes[0] with{NativeWidthR8=(byte)width};
                (changed??=(InkPath[])paths.Clone())[i]=line;
                notice?.Invoke(p.First,"Air Hold",$"仅互通副本改用竖直 Air Slide 接已有宽 {width} 的 Up，Action 保持宽 {p.Nodes[0].Width}。");
                continue;
            }
            if(p.Pen is not ("line" or "slide"))continue;
            var first=p.Nodes[0];var site=Axis.Of(first);
            bool slide=p.Pen=="slide";
            if(slide||SkyChange109.Hits(p) is not [..,var t]||t!=p.Last)
                Put(tails,SharedCaps813.Key(p,p.Nodes[^1]),i);
            if(p.SharedHead813||p.Nodes[1].Tick<=p.First)continue;
            if(slide){
                if(anchors.Rail.Contains(site)||anchors.Arrows.Contains((site,first.Width)))continue;
                if(!first.Guide){
                    var key=SharedCaps813.Key(p,first);
                    if(!restarts.TryAdd(key,i))restarts[key]=-1;
                    continue;
                }
                if(p.Ex)continue;
            }else if(anchors.Rooted.Contains(site)||anchors.Busy.Contains(site))continue;
            Put(heads,SharedCaps813.Key(p,first),i);
        }
        // An independent SLC/SXC still contributes its terminal judgement in
        // C2S. Encode a restart as one keyed relay in the detached counting
        // and export copies. Keep the original EX, start ramp and IDs in the
        // editable project. Never remove an AIR anchor or guess a branch.
        foreach(var (site,index) in restarts){
            if(index<0||heads.ContainsKey(site)||!tails.TryGetValue(site,out var ends)||ends.Count!=1)continue;
            int prior=ends[0];
            var a=paths[prior];var b=paths[index];
            if(!SharedCaps813.RestartsAt(a,b))continue;
            (changed??=(InkPath[])paths.Clone())[prior]=SharedCaps813.TailGuide(a,false);
            Put(heads,site,index);
        }
        paths=changed??paths;
        if(heads.Count==0)return paths;
        var next=new Dictionary<int,int>();
        var linked=new HashSet<int>();
        foreach(var (key,after) in heads){
            if(!tails.TryGetValue(key,out var before))continue;
            var head=paths[after[0]];
            bool mirror=before.Count==2&&after.Count==1&&MirrorJoin(paths[before[0]],paths[before[1]],head);
            if(mirror){
                if(paths[before[0]].Nodes[0].AxisX>paths[before[1]].Nodes[0].AxisX)before.Reverse();
            }else if(before.Count!=after.Count||after.Count>1&&
                (head.Pen!="slide"||after.Any(i=>!head.Nodes.SequenceEqual(paths[i].Nodes))))continue;
            for(int j=0;j<after.Count;j++){
                var a=paths[before[j]];var b=paths[after[j]];
                var end=a.Nodes[^1];var start=b.Nodes[0];
                if(a.Id==b.Id||end.HeightZ!=start.HeightZ||
                    start.NativeWidthR8!=0&&start.NativeWidthR8!=end.NativeWidthR8)continue;
                linked.Add(after[j]);next.Add(before[j],after[j]);
                if(mirror)notice?.Invoke(key.Tick,"Air Slide","两条对称轨迹汇合。副本续接左侧来线，另一条保留原尾，Action 只写一次。");
                else if(a.Pen=="line")converted?.Invoke(key.Tick,"Air Slide","接为连续空中轨迹，不补 Tap 或起点箭头。");
                else if(!start.Guide&&b.TapEffectR8 is not (null or 2))
                    notice?.Invoke(key.Tick,"Slide","导出时接点合为一次中继判定，后段的 EX 背景效果仅保留在工程中。");
                else if(!start.Guide)converted?.Invoke(key.Tick,"Slide",
                    "副本将接点写成一次中继判定，EX 跟随整条线的起点。工程保留两段及各自的起始渐变。");
                else converted?.Invoke(key.Tick,"Slide",end.Guide?"接为无判定控制点，保留原轨迹。":"接为中继节点，保留一次判定。");
            }
        }
        if(next.Count==0)return paths;
        var result=new List<InkPath>(paths.Length-next.Count);
        for(int i=0;i<paths.Length;i++){
            if(linked.Contains(i))continue;
            if(!next.ContainsKey(i)){result.Add(paths[i]);continue;}
            var chain=new List<InkPath>{paths[i]};
            for(int j=i;next.TryGetValue(j,out int following);j=following)chain.Add(paths[following]);
            var merged=Merge(chain);
            // A silent ground join must not reset the sustain cadence. Keep
            // the visible tail's ID for the one-to-one green marker lookup.
            if(counting&&merged.Pen=="slide")merged=merged with{Id=chain[^1].Id};
            result.Add(merged);
        }
        return [..result];
    }
}
