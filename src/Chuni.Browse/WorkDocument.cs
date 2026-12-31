using Chuni.Core.Editing;
using Chuni.Core.Text;
using Chuni.Core.Binary;
namespace M11;

public sealed record Tap(long Tick,int X,int Width,int Axis=0);
public sealed record Target(Guid Document,long Revision,int Index,Tap Note);
public sealed class TapClipboard
{
    internal readonly Guid Owner;
    internal readonly Tap[] Notes;
    internal TapClipboard(Guid owner,Tap[] notes){Owner=owner;Notes=notes;}
    public int Count=>Notes.Length;
    public Tap Anchor=>Notes[0];
    public Tap[] At(long tick,int x)=>Notes.Select(n=>n with{
        Tick=checked(tick+(n.Tick-Anchor.Tick)),X=checked(x+(n.X-Anchor.X))}).ToArray();
}
public sealed partial class WorkDocument
{
    // The private working editor is never used as the published scene.
    // No command may publish until the whole group passes the independent read.
    sealed class Core
    {
        public readonly MgcfEditor? Text;
        public readonly MgxcEditor? Binary;
        public Core(byte[] bytes,Chart chart){
            if(chart.Info.Format=="MGCF0/V2")Text=MgcfEditor.Open(bytes);
            else if(chart.Info.Format=="MGXC/4")Binary=MgxcEditor.Open(bytes);
            else throw new ChartEditException("WRITE_LOCK_MARKER","只读模式");
        }
        public string? Title(){
            try{return Text?.GetTitle()??Binary!.GetTitle();}
            catch(ChartEditException e) when(e.Code is "AMBIGUOUS_TITLE" or "INVALID_TITLE"){return null;}
        }
        public Dictionary<int,Tap> Index(Chart chart){
            var taps=new Dictionary<int,Tap>();
            foreach(int i in Text?.GetIndependentTapNoteIndices()??Binary!.GetIndependentTapRecordIndices()){
                var n=chart.Physical[i];
                if(n.Kind!=Kind.Tap)throw new InvalidDataException("独立 TAP 索引与物理序号不符");
                taps.Add(i,new((long)n.Tick,(int)n.X,(int)n.Width,n.Axis));
            }
            return taps;
        }
        public byte[] Build()=>Text?.BuildBytes()??Binary!.BuildBytes();
        public byte[] Save(string path,string source)=>Text?.SaveCopy(path,source)??Binary!.SaveCopy(path,source);
        public void Run(Change c){
            var t=Text;var b=Binary;
            if(c.Title!=null){if(t!=null)t.SetTitle(c.Title);else b!.SetTitle(c.Title);}
            else if(c.After is not {} n){if(t!=null)t.DeleteTap(c.Index);else b!.DeleteTap(c.Index);}
            else if(c.Before is not {} old){
                var add=new NewTap(n.Tick,n.X,n.Width,n.Axis);
                if(t!=null)t.AddTap(add);else b!.AddTap(add);
            }else{
                var patch=new TapPatch(old.Tick==n.Tick?null:n.Tick,old.X==n.X?null:n.X,
                    old.Width==n.Width?null:n.Width,old.Axis==n.Axis?null:n.Axis);
                if(t!=null)t.MoveTap(c.Index,patch);else b!.MoveTap(c.Index,patch);
            }
        }
        public void Traverse(bool back){
            if(Text!=null){if(back)Text.Undo();else Text.Redo();}
            else if(back)Binary!.Undo();else Binary!.Redo();
        }
    }
    internal sealed record Change(int Index,Tap? Before,Tap? After,string? Title=null);
    sealed record Step(string From,string To,Change[] Changes,int[] Previous,int[] Selected);
    sealed record Snapshot(Chart Chart,Parsed Image,byte[] Bytes,Dictionary<int,Tap> Taps,string? Title,long Revision,int[] Selected);
    readonly Core core;
    volatile Snapshot live;
    byte[] current=>live.Bytes;
    readonly Stack<Step> past=new(),future=new();
    public static bool Allowed(Chart c)=>c.Info.Format is "MGCF0/V2" or "MGXC/4";
    public Guid Id {get;}=Guid.NewGuid();
    public string Source {get;}
    public Chart Original {get;}
    public Chart Chart=>live.Chart;
    public string? Title=>live.Title;
    public long Revision=>live.Revision;
    public string? LastExport {get;private set;}
    public bool Dirty=>saved!=Chart.Info.Hash;
    public int UndoCount=>past.Count;
    public int RedoCount=>future.Count;
    public int BuildCount {get;private set;}
    public int ParseCount {get;private set;}
    public int[] Selection=>[..live.Selected];
    public int TapCount=>live.Taps.Count;
    public IEnumerable<Target> Taps{
        get{var s=live;return s.Taps.Select(k=>new Target(Id,s.Revision,k.Key,k.Value));}
    }
    public Target? Find(int index){var s=live;return s.Taps.TryGetValue(index,out var n)?new(Id,s.Revision,index,n):null;}
    string saved;
    public WorkDocument(Opened source)
    {
        if(!Allowed(source.Chart))throw new ChartEditException("WRITE_LOCK_MARKER","只读模式 · 不允许创建工作副本");
        Source=source.Source;Paths.Check(Source);
        var bytes=File.ReadAllBytes(Source);
        Original=Chart.Parse(bytes,out var image);
        if(Original.Info.Hash!=source.Chart.Info.Hash)throw new IOException("源谱已更改，请重新打开");
        core=new(bytes,Original);saved=Original.Info.Hash;
        live=new(Original,image,bytes,core.Index(Original),core.Title(),0,[]);
    }
    static void Same(byte[] a,byte[] b){
        if(!a.AsSpan().SequenceEqual(b))throw new InvalidDataException("内核重建与预期修订不一致");
    }
    Target[] Validate(IEnumerable<Target> selection){
        var targets=selection.ToArray();var seen=new HashSet<int>();
        if(targets.Length==0)throw new InvalidOperationException("请先选择独立 TAP");
        foreach(var t in targets)
            if(Find(t.Index)!=t || !seen.Add(t.Index))throw new InvalidOperationException($"#{t.Index} 非独立 TAP、重复目标或修订已失效");
        return targets;
    }
    public TapClipboard Copy(IEnumerable<Target> selection){
        lock(commit){
            var group=Validate(selection);
            // NewTap only recreates the plain form used here. Never silently
            // discard suffixes, reserved bits, non-default height or variation.
            var text=live.Image.Text?.Rows.Where(r=>r.Note!=null).ToArray();
            foreach(var item in group){
                bool plain=text!=null?text[item.Index].Fields is ["t","N","N","N",_,_,_,"8",_,"0"]:
                    live.Image.Binary!.Notes[item.Index] is {Direction:0,Modifier:0,Variation:0,Byte5:0,HeightWord:80,Extra:null};
                if(!plain)throw new InvalidOperationException($"#{item.Index} 含不能完整复制的附加属性，整组未复制");
            }
            return new(Id,group.Select(x=>x.Note).ToArray());
        }
    }
    public void Paste(TapClipboard buffer,long tick,int x,int[]? previous=null){
        if(buffer.Owner!=Id)throw new InvalidOperationException("剪贴板属于另一份工作副本");
        AddMany(buffer.At(tick,x),previous);
    }
    public void Rename(string title,int[]? selection=null){
        lock(commit){if(title!=Title)Apply([new(-1,null,null,title)],selection??[],selection??[]);}
    }
    public void Delete(Target target)=>DeleteMany([target]);
    public void DeleteMany(IEnumerable<Target> targets){
        lock(commit){
            var group=Validate(targets);
            Apply(group.OrderByDescending(x=>x.Index).Select(t=>new Change(t.Index,t.Note,null)).ToArray(),
                group.Select(t=>t.Index).ToArray(),[]);
        }
    }
    public void Move(Target target,Tap note){
        lock(commit){Validate([target]);if(note!=target.Note)Apply([new(target.Index,target.Note,note)],[target.Index],[target.Index]);}
    }
    public void Shift(IEnumerable<Target> targets,long ticks,int lanes){
        lock(commit){
            var group=Validate(targets);
            if(ticks==0 && lanes==0)return;
            var ids=group.Select(t=>t.Index).ToArray();
            Apply(group.Select(t=>new Change(t.Index,t.Note,t.Note with{
                Tick=checked(t.Note.Tick+ticks),X=checked(t.Note.X+lanes)})).ToArray(),ids,ids);
        }
    }
    public void Add(Tap note)=>AddMany([note]);
    public void AddMany(IEnumerable<Tap> notes,int[]? previous=null){
        lock(commit){
            var changes=notes.Select((n,i)=>new Change(Chart.Info.Records+i,null,n)).ToArray();
            Apply(changes,previous??[],changes.Select(c=>c.Index).ToArray());
        }
    }
    internal int InjectFailure {get;set;}
    void Apply(Change[] changes,int[] previous,int[] selected){
        if(changes.Length==0)throw new InvalidOperationException("空选区");
        var changed=changes.Select(c=>c.Index).ToHashSet();
        var occupied=live.Taps.Where(x=>!changed.Contains(x.Key)).Select(x=>x.Value).ToHashSet();
        foreach(var c in changes){
            if(c.After is not {} n)continue;
            if(n.Tick is <0 or >1000000000 || n.X is <0 or >15 || n.Width is <1 or >16 || n.X+n.Width>16 ||
               n.Axis<0 || (n.Axis!=0 && !Chart.Physical.Any(x=>x.Axis==n.Axis)))
                throw new InvalidDataException($"TAP #{c.Index} 越界或未知轴 · tick {n.Tick} / X {n.X} / 宽 {n.Width}");
            if(!occupied.Add(n))throw new InvalidDataException($"重复 TAP #{c.Index} · tick {n.Tick} / X {n.X}");
        }
        int done=0;
        try{
            foreach(var change in changes){
                core.Run(change);done++;
                if(InjectFailure==done)throw new InvalidOperationException("注入失败 #"+done);
            }
            var next=Review(selected);
            CheckDiff(live,next,changes);
            past.Push(new(Chart.Info.Hash,next.Chart.Info.Hash,changes,[..previous],[..selected]));
            future.Clear();live=next;
            Record("edit",past.Peek());
        }catch{
            for(int i=0;i<done;i++)core.Traverse(true);
            // A speculative command clears M0.4's redo stack. Restore the old
            // branch by replaying its exact commands, then rewind as a unit.
            if(done>0 && future.Count>0){
                int count=0;
                foreach(var step in future)foreach(var c in step.Changes){core.Run(c);count++;}
                while(count-->0)core.Traverse(true);
            }
            throw;
        }
    }
    Snapshot Review(int[] selected){
        BuildCount++;var data=core.Build();
        ParseCount++;var chart=Chart.Parse(data,out var image);
        return new(chart,image,data,core.Index(chart),core.Title(),Revision+1,[..selected]);
    }
    public void Undo()=>Traverse(past,future,true);
    public void Redo()=>Traverse(future,past,false);
    void Traverse(Stack<Step> from,Stack<Step> to,bool undo){
        lock(commit){
            var step=from.Peek();
            if(Chart.Info.Hash!=(undo?step.To:step.From))throw new InvalidOperationException("历史基线不匹配");
            int done=0;
            try{
                foreach(var _ in step.Changes){core.Traverse(undo);done++;}
                var next=Review(undo?step.Previous:step.Selected);
                if(next.Chart.Info.Hash!=(undo?step.From:step.To))throw new InvalidDataException("历史回读不一致");
                to.Push(step);from.Pop();live=next;
                Record(undo?"undo":"redo",step);
            }catch{while(done-->0)core.Traverse(!undo);throw;}
        }
    }
    public static long Snap(Timing time,double raw,int divisions)
    {
        if(divisions==0)return checked((long)Math.Round(raw,MidpointRounding.AwayFromZero));
        var meter=time.Measures[time.Index(raw)];
        long denominator=checked(meter.Bottom*(long)divisions);
        decimal origin=(decimal)meter.Tick;
        var step=decimal.Round(((decimal)raw-origin)*denominator/1920,0,MidpointRounding.AwayFromZero);
        return checked((long)decimal.Round(origin+step*1920/denominator,0,MidpointRounding.AwayFromZero));
    }
}
