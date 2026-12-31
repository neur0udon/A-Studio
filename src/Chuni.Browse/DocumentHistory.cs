namespace M11;

public sealed record Finding(int Index,long Tick,string Location,string Message){
    public override string ToString()=>$"{Message}    ·    {Location}    ·    tick {Tick}";
}

public sealed partial class WorkDocument
{
    internal Project? Owner;
    internal sealed record Command(long Revision,string Before,string After,string Mode,Change[] Changes,int[] Previous,int[] Selected);
    void Record(string mode,Step step){
        if(Owner==null)return;
        bool back=mode=="undo";
        Owner.Post(new(Revision,back?step.To:step.From,back?step.From:step.To,mode,
            mode=="edit"?step.Changes:[],step.Previous,step.Selected));
    }
    internal void Replay(Command c){
        if(Owner!=null || c.Revision!=Revision+1 || c.Before!=Chart.Info.Hash)
            throw new InvalidDataException("命令基线或序号不连续");
        switch(c.Mode){
            case "undo": Undo();break;
            case "redo": Redo();break;
            case "edit":
                var a=c.Changes;
                bool valid=a.Length==1 && a[0] is {Index:-1,Title:not null,Before:null,After:null} && Title!=null ||
                    a.Select((x,i)=>x.Title==null && x.Before==null && x.After!=null && x.Index==Chart.Info.Records+i).All(x=>x) ||
                    a.All(x=>x.Title==null && x.Before!=null && Find(x.Index)?.Note==x.Before) &&
                    (a.All(x=>x.After!=null) || a.All(x=>x.After==null) && a.SequenceEqual(a.OrderByDescending(x=>x.Index)));
                if(!valid)throw new InvalidDataException("日志操作不属于可写对象");
                Apply(a,c.Previous,c.Selected);
                break;
            default:throw new InvalidDataException("日志动作未知");
        }
        if(Chart.Info.Hash!=c.After)throw new InvalidDataException("重放哈希不符");
    }
    internal WorkDocument(string source,Chart original,byte[] bytes,long rev,string expected){
        Source=source;Original=original;
        var chart=Chart.Parse(bytes,out var image);
        if(rev<0 || chart.Info.Hash!=expected || chart.Info.Format!=original.Info.Format ||
           chart.SongId!=original.SongId || chart.Difficulty!=original.Difficulty)
            throw new InvalidDataException("工作版本与清单的格式、指纹或难度不符");
        core=new(bytes,chart);saved=expected;
        live=new(chart,image,bytes,core.Index(chart),core.Title(),rev,[]);
    }
    internal void Mark(string hash)=>saved=hash;
    internal void Exclusive(Action body){lock(commit)body();}
    internal string CompareExternal(string path,Chart baseline){
        try{
            var other=Chart.Read(path);
            static string Diff(Chart a,Chart b){
                if(a.Info.Hash==b.Info.Hash)return "相同";
                var diffs=new List<string>();
                if(a.Info.Title!=b.Info.Title)diffs.Add("标题 "+b.Info.Title);
                int limit=Math.Min(a.Physical.Length,b.Physical.Length);
                if(a.Physical.Length!=b.Physical.Length)diffs.Add($"节点 {a.Physical.Length} → {b.Physical.Length}");
                for(int i=0;i<limit;i++)if(a.Physical[i]!=b.Physical[i]){
                    diffs.Add($"首处 #{i} tick {a.Physical[i].Tick} → {b.Physical[i].Tick}");break;}
                return diffs.Count>0?string.Join("，",diffs):"其他字段或原始字节变化";
            }
            return $"基线 {baseline.Info.Hash[..12]} · 本地 {Chart.Info.Hash[..12]}（{Diff(baseline,Chart)}） · 外部 {other.Info.Hash[..12]}（{Diff(baseline,other)}）";
        }catch(Exception ex){return "外部谱面不可读 · "+ex.Message;}
    }
    public Finding[] Inspect(){
        var s=live;var issues=new List<Finding>();var nodes=s.Chart.Physical;
        var lines=s.Image.Text?.Rows.Where(x=>x.Note!=null).Select(x=>x.Number).ToArray();
        string At(int i)=>$"#{i} "+(lines!=null?$"第 {lines[i]} 行":$"dat2 +文件偏移 0x{s.Image.Binary!.Notes[i].Offset:X}");
        if(string.IsNullOrWhiteSpace(s.Title))issues.Add(new(-1,0,"元数据","标题为空或无法唯一定位"));
        foreach(var m in s.Chart.Info.Warnings)issues.Add(new(-1,0,"文件结构",m));
        var occupied=new Dictionary<(long,int,int),int>();
        for(int i=0;i<nodes.Length;i++){
            var node=nodes[i];long t=(long)node.Tick;
            void Warn(string text)=>issues.Add(new(i,t,$"{At(i)} · 轴 {node.Axis} · X {node.X} · 宽 {node.Width}",text));
            if(node.Kind is Kind.Unknown or Kind.Reserved)Warn("需人工核对的类型");
            if(t<0 || node.X<0 || node.Width<=0 || node.X+node.Width>16)Warn("预期 tick ≥ 0，横向区间在 0–16 内");
            if(!s.Taps.TryGetValue(i,out var tap))continue;
            bool warned=false;
            for(int lane=Math.Max(0,tap.X);lane<Math.Min(16,(long)tap.X+tap.Width);lane++){
                var key=(tap.Tick,tap.Axis,lane);
                if(occupied.TryGetValue(key,out int other)){
                    if(!warned)Warn($"与 #{other} 的 TAP 同刻同轴重叠");
                    warned=true;continue;
                }
                occupied[key]=i;
            }
        }
        return issues.OrderBy(x=>x.Tick).ToArray();
    }
}
