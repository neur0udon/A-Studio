namespace AStudio;

// Only the exchange copy has native chains. The editable strokes, IDs and
// per-section properties in the project remain intact, including on failure.
internal static partial class MargreteSeams813 {
    internal static (long Tick,double Bpm)[] BaseTempos(byte[] bytes){
        if(!MargreteBinary.IsBinary(bytes))return [];
        try{
            var events=Chuni.Core.Binary.MgxcLayout.Inspect(MargreteBinary.Prepare(bytes)).Events;
            var ticks=new List<(long Tick,double Bpm)>();
            foreach(var e in events)if(e.Tag=="bpm "){
                if(e.Values.Count!=2||e.Values[0].Integer is not {} tick||e.Values[1].Real is not {} bpm)return [];
                ticks.Add(((long)tick,bpm));
            }
            return [..ticks];
        }catch(Exception ex)when(ex is InvalidDataException or ArgumentException or OverflowException){
            // Missing clock data is diagnosed at the affected Hold, never
            // replaced with a guessed BPM.
            return [];
        }
    }

    static string Name(InkPath p)=>p.Pen switch{
        "slide"=>"Slide","hold"=>"Hold","line"=>"Air Slide","airhold"=>"Air Hold","crush"=>"Crush",_=>p.Pen
    };

    sealed class Mounts {
        readonly HashSet<(long Tick,double X,int W)> ex=[],air=[];
        readonly HashSet<(long Tick,double X)> rails=[];
        internal Mounts(InkPath[] paths,MargreteRow[]? originals){
            void Arrow(long t,double x,int w){
                air.Add((t,x,w));air.Add((t,x,0)); // Air Slide matches an axis, regardless of width.
            }
            if(originals!=null)foreach(var n in originals){
                if(n.Axis!=0)continue;
                double x=n.X+n.Width*.5;
                if(n.Kind==2)ex.Add((n.Tick,x,n.Width));
                if(n.Kind==7||n.Kind is 8 or 9&&n.Phase==1)Arrow(n.Tick,x,n.Width);
            }
            foreach(var p in paths){
                var n=p.Nodes[0];
                double x=AirHeads110.KeyX(n.AxisX);
                if(p.Ex)ex.Add((p.First,x,n.Width));
                if(ArrowGlyph.Valid(p.Pen))Arrow(p.First,x,n.Width);
                if(p.SharedHead813)continue;
                if(p.Pen=="line")rails.Add((p.First,x));
                if(p.Pen=="airhold")Arrow(p.First,x,n.Width);
            }
        }
        internal bool Ex(PenNode n)=>ex.Contains((n.Tick,AirHeads110.KeyX(n.AxisX),n.Width));
        internal bool Air(PenNode n,bool axis=false){
            double x=AirHeads110.KeyX(n.AxisX);
            return air.Contains((n.Tick,x,axis?0:n.Width))||rails.Contains((n.Tick,x));
        }
    }

    internal static InkPath[] ForExport(InkPath[] paths,Action<long,string,string> error,
        Action<long,string,string> notice)=>ForExport(paths,error,notice,null,null);

    internal static InkPath[] ForExport(InkPath[] paths,Action<long,string,string> error,
        Action<long,string,string> notice,MargreteRow[]? originals,(long Tick,double Bpm)[]? tempos){
        if(!paths.Any(p=>p.SharedHead813))return paths;
        var mounts=new Mounts(paths,originals);
        var heads=new Dictionary<SharedCaps813.Site,int>();
        var previous=new int[paths.Length];
        var next=new int[paths.Length];
        Array.Fill(previous,-1);Array.Fill(next,-1);
        bool failed=false;
        void Fail(InkPath p,string reason){
            failed=true;
            error(p.First,Name(p),reason);
        }
        // Continue collecting unrelated diagnostics without generating extra
        // "headless Slide" errors for a chain already rejected here.
        InkPath[] Rejected()=>Array.ConvertAll(paths,SharedCaps813.Reset);

        for(int i=0;i<paths.Length;i++){
            var b=paths[i];
            if(!b.SharedHead813)continue;
            var n=b.Nodes[0];
            if(b.Ex||b.Pen is "hold" or "slide"&&mounts.Ex(n))
                Fail(b,"接点有 EX 起点，无法将它改成普通中继判定。");
            else if(b.Pen!="crush"&&mounts.Air(n,b.Pen=="line"))
                Fail(b,"接点有 AIR 箭头或空中长线起点，续接会改变挂靠关系。");
            else if(b.Nodes.Length<2||b.Nodes[1].Tick<=b.First)
                Fail(b,"续接后的第一段需要有时长，以免同拍拐角改变接点判定的位置。");
            else if(b.Pen is "slide" or "crush"&&!n.Guide)
                Fail(b,"接点已有独立头键，请重新确认是否共用前段尾键。");
            else if(!heads.TryAdd(SharedCaps813.Key(b,n),i))
                Fail(b,"多个后段要共用同一尾键，原生长线无法在此分叉。");
        }
        // A valid predecessor always starts strictly earlier. Each request
        // and each tail is inspected once, even for large coincident stacks.
        for(int i=0;i<paths.Length;i++){
            var a=paths[i];
            if(a.First>=a.Last||!heads.TryGetValue(SharedCaps813.Key(a,a.Nodes[^1]),out int j)||
               !SharedCaps813.Match(a,paths[j]))continue;
            if(previous[j]==-2)continue;
            if(previous[j]>=0){
                previous[j]=-2;Fail(paths[j],"接点有多个可用尾键，无法唯一确定前一段。");continue;
            }
            previous[j]=i;next[i]=j;
        }
        var holds=new List<(long Tick,int Index,bool Begin)>();
        foreach(int j in heads.Values){
            var b=paths[j];
            if(previous[j]==-2)continue;
            if(previous[j]<0){Fail(b,"未找到同类型、同位置且有尾判定的前段，请检查共用接点。");continue;}
            var a=paths[previous[j]];
            if(b.Pen=="crush"&&(a.CrushColor!=b.CrushColor||a.CrushSpin!=b.CrushSpin))
                Fail(b,"两段的装饰线颜色或旋转轴不同，原生 Crush 每条线只能使用一组设置。");
            if(b.Pen is "line" or "crush"&&a.Nodes[^1].HeightZ!=b.Nodes[0].HeightZ)
                Fail(b,"接点两侧的实际高度不同，无法保持原有轨迹。");
            if(b.Pen=="line"&&b.Nodes[0].NativeWidthR8!=0&&
               b.Nodes[0].NativeWidthR8!=a.HitWidth813(a.Nodes[^1]))
                Fail(b,"接点的原生轴宽与前一段 Action 键宽不同，无法保留两侧设置。");
            if(b.Pen=="hold"){
                holds.Add((a.First,j,true));holds.Add((b.First,j,false));
            }
        }
        if(holds.Count>0)CheckHolds(paths,holds,tempos,mounts,Fail);
        if(failed)return Rejected();

        var result=new List<InkPath>(paths.Length-heads.Count);
        for(int i=0;i<paths.Length;i++){
            if(previous[i]>=0)continue;
            var root=paths[i];
            if(next[i]<0){result.Add(root);continue;}
            var chain=new List<InkPath>();
            for(int j=i;j>=0;j=next[j])chain.Add(paths[j]);
            var merged=Merge(chain);
            if(merged.Pen=="crush"&&!CrushFits(merged,root)){
                Fail(chain[1],"共用接点后的 Crush 判定无法用一条从头起算的等间隔序列表达。");
                continue;
            }
            result.Add(merged);
            string how=root.Pen=="hold"?"接点由续按判定覆盖":"每个接点保留一次判定";
            notice(chain[1].First,Name(root),$"仅在互通副本中连接 {chain.Count} 段，{how}。");
        }
        return failed?Rejected():[..result];
    }

    static InkPath Merge(List<InkPath> chain){
        var root=chain[0];
        // Curves and Slide visibility belong to the arriving node. Discard
        // only the duplicate start, keeping the prior endpoint unchanged.
        var nodes=new List<PenNode>();
        if(root.Pen is "hold" or "airhold"){
            nodes.Add(root.Nodes[0]);nodes.Add(chain[^1].Nodes[^1]);
        }else{
            nodes.Add(root.Nodes[0]);
            foreach(var p in chain){
                if(p.Nodes[0].NativeStepR8)nodes[^1]=nodes[^1] with{NativeStepR8=true};
                for(int k=1;k<p.Nodes.Length;k++)nodes.Add(p.Nodes[k]);
            }
        }
        var merged=root with{Nodes=[..nodes]};
        if(root.Pen is not ("line" or "airhold"))return merged;
        var actions=new List<long>();
        List<int>? widths=chain.Any(p=>p.ActionWidths81!=null)?[]:null;
        foreach(var p in chain){
            var hits=SkyChange109.Hits(p);
            actions.AddRange(hits);
            if(widths!=null)for(int k=0;k<hits.Length;k++)widths.Add(p.ActionWidths81?[k]??0);
        }
        return merged with{Actions=[..actions],ActionWidths81=widths?.ToArray()};
    }

    static bool CrushFits(InkPath merged,InkPath root){
        if(root.CrushInterval is not uint period)
            return MargreteInterval.TryEncode(merged.First,merged.Last,
                merged.Nodes.Where(n=>!n.Guide).Select(n=>n.Tick).ToArray(),out _);
        // A periodic first stroke may be followed by individual node hits.
        // Its cadence must continue exactly. Never expand dense periodic runs.
        if(period is 0 or >=int.MaxValue||(root.Last-root.First)%period!=0)return false;
        long expected=root.Last+period;
        for(int i=root.Nodes.Length;i<merged.Nodes.Length;i++){
            var n=merged.Nodes[i];
            if(n.Guide)continue;
            if(n.Tick!=expected)return false;
            expected+=period;
        }
        return expected>merged.Last;
    }

    // Native ground Hold has no editable middle step. A join is lossless
    // only where the continuous sustain clock already produces a judgement.
    // Equal phases coalesce at each tempo boundary. There are at most 1920
    // distinct next ticks (the longest possible step), even for stacked Holds.
    sealed class Phase(long tick){
        internal long Next=tick;
        internal int Users=1;
        internal Phase? Parent;
        internal Phase Root(){
            var p=this;
            while(p.Parent is {} other){p.Parent=other.Parent??other;p=other;}
            return p;
        }
        internal long AtOrAfter(long t,int step)=>Next>=t?Next:Next+((t-Next+step-1)/step)*step;
    }
    static void CheckHolds(InkPath[] paths,List<(long Tick,int Index,bool Begin)> events,
        (long Tick,double Bpm)[]? tempos,Mounts mounts,Action<InkPath,string> fail){
        if(tempos==null||tempos.Length==0||tempos.Any(t=>t.Tick<0||t.Bpm<=0||!double.IsFinite(t.Bpm))){
            fail(paths[events[0].Index],"无法确定有效 BPM，不能核实 Hold 接点的续按判定。");return;
        }
        var rates=tempos.OrderBy(t=>t.Tick).ToArray();
        var runs=new Dictionary<int,Phase>();
        var live=new List<Phase>();
        var unique=new Dictionary<long,Phase>();
        int k=0,step=0;
        foreach(var (t,index,begin) in events.OrderBy(e=>e.Tick)){
            while(k<rates.Length&&rates[k].Tick<=t){
                var (at,bpm)=rates[k++];
                int stride=ComboIndex.Interval(bpm);
                if(stride==step)continue;
                if(live.Count>0){
                    unique.Clear();
                    int count=0;
                    for(int j=0;j<live.Count;j++){
                        var p=live[j];
                        if(p.Users==0)continue;
                        p.Next=p.AtOrAfter(at,step);
                        if(unique.TryGetValue(p.Next,out var same)){p.Parent=same;same.Users+=p.Users;}
                        else{unique.Add(p.Next,p);live[count++]=p;}
                    }
                    live.RemoveRange(count,live.Count-count);
                }
                step=stride;
            }
            var b=paths[index];
            if(step==0){fail(b,"前段起点没有有效 BPM，无法核实 Hold 接点判定。");return;}
            if(begin){
                var phase=new Phase(t);
                runs.Add(index,phase);live.Add(phase);
            }else{
                var phase=runs[index].Root();
                if(phase.AtOrAfter(t,step)!=t||t+step>b.Last&&mounts.Air(b.Nodes[^1]))
                    fail(b,"延长 Hold 会少一次接点判定。请将接点对齐续按节拍，或恢复独立头键。");
                phase.Users--;
                runs.Remove(index);
            }
        }
    }
}
