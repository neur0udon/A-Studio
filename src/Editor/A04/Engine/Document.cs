using System.Security.Cryptography;
namespace AStudio;

internal sealed record Item(int Index,long Tick,int X,int Width,string Kind,string Location,Ref? Reference,string? Block){
    internal bool GroundTap {get;init;}
    internal bool GroundChain {get;init;}
    internal Variant? ClaimKind=>GroundTap||GroundChain?Variant.Tap:Reference?.Short.Kind;
}
internal sealed record Frame(RevisionKey Key,string Layout,ImmutableArray<Item> Items,int UndoCount,int RedoCount,bool Dirty){
    // Independent of per-note eligibility. A protected tail or an absent line ending
    // can prevent appending even when some existing notes can still be edited.
    internal string? AppendBlock {get;init;}
    internal int ShortRows {get;init;}
    // Exclusively from a canonical empty origin or a pinned B/T/G control.
    internal bool WorkingCopy {get;init;}
    internal bool NativeLayers {get;init;}
    internal LedgerSize Ledger {get;init;}
}
internal sealed record Change(int Index,Shape? Before,Shape? After);
internal sealed record Entry(int Revision,string Before,string After,string Mode,Change[] Changes);

internal sealed partial class Document
{
    readonly object gate=new();
    readonly ReviewedSession session;
    readonly List<Entry> ledger=[];
    readonly M11.Timing clock;
    internal ImmutableArray<M11.Signature> Signatures=>[..clock.Measures];
    readonly string family,song,difficulty;
    Frame frame;
    string saved;
    bool failPublication;
    internal string SourceHash {get;}
    internal Frame View { get {lock(gate)return frame;} }
    internal (int Builds,int Reads) Meter {get {lock(gate)return session.Meter;}}
    internal static Document Working(byte[] source)=>new(source,true);
    internal Document(byte[] source):this(source,false){}
    private Document(byte[] source,bool working){

        ArgumentNullException.ThrowIfNull(source);
        var bytes=source.ToArray();
        // No disk lookup in the desktop model. Only the sealed byte[] parser and snap math.
        if(BlankSeed.TryRead(bytes,out var layout,out var identity)){
            canonicalStart81=true;
            clock=new M11.Timing([new(0,4,4)],[]);
            family=layout=="B"?"MGXC/4":"MGCF0/V2";
            song=BlankSeed.SongId(layout,identity);difficulty=BlankSeed.Difficulty;
            saved=SourceHash=LabFiles.Digest(bytes);
            session=new ReviewedSession(bytes,working);
            var zero=session.Describe();
            frame=zero with{Ledger=LedgerSize.Initial(zero,SourceHash,bytes.Length)};
            CheckBlank(bytes,frame);
            return;
        }
        if(MargreteBinary.Empty81(bytes)){
            (clock,song,difficulty)=ReadEmpty81(bytes);
            family="MGXC/4";
            saved=SourceHash=LabFiles.Digest(bytes);
            session=new ReviewedSession(bytes,working);
            var zero=session.Describe();
            frame=zero with{Ledger=LedgerSize.Initial(zero,SourceHash,bytes.Length)};
            CheckBlank(bytes,frame);
            return;
        }
        var chart=M11.Chart.Parse(bytes);
        if(chart.Info.Format is not ("MGXC/4" or "MGCF0/V2"))
            throw new ChartEditException("WRITE_LOCK_MARKER","标记 2 或不支持的布局，仅可检查");
        clock=chart.Time;family=chart.Info.Format;song=chart.SongId;difficulty=chart.Difficulty;
        saved=SourceHash=chart.Info.Hash;
        session=new ReviewedSession(bytes,working);
        var first=session.Describe();
        frame=first with{Ledger=LedgerSize.Initial(first,SourceHash,bytes.Length)};
        ValidateDesktop(chart,frame);
    }
    // Prepared inside the candidate fence before ShortSession touches either
    // history stack. This object never exposes the candidate editor to a callback.
    internal sealed class Publication(Frame before,string saved,string mode,Change[] changes,bool fail,bool replaying){
        internal Frame Next {get;private set;}=null!;
        internal Entry Record {get;private set;}=null!;
        internal void Prepare(Frame projected,int size){
            var k=projected.Key;
            var layout=projected.Layout;
            // Removing every e/f/d row erases the column-count witness. A live
            // session retains its lineage; an independently opened file stays V2.
            if(layout=="V2" && before.Layout is "T" or "G")layout=before.Layout;
            var expected=mode switch {
                "edit"=>(before.UndoCount+1,0),
                "undo"=>(before.UndoCount-1,before.RedoCount+1),
                "redo"=>(before.UndoCount+1,before.RedoCount-1),
                _=>throw new InvalidDataException("未知的历史动作")
            };
            if(k.Document!=before.Key.Document||k.Revision!=checked(before.Key.Revision+1)||k.Hash==before.Key.Hash||
               layout!=before.Layout||expected!=(projected.UndoCount,projected.RedoCount)||
               mode=="edit" && projected.Items.Length!=before.Items.Length+changes.Count(c=>c.Before==null)-changes.Count(c=>c.After==null))
                throw new InvalidDataException("候选修订、布局或历史与计划不符");
            Next=projected with{Layout=layout,Dirty=k.Hash!=saved};
            Record=new(k.Revision,before.Key.Hash,k.Hash,mode,changes);
            Next=Next with{Ledger=before.Ledger.Append(Next,Record,size,replaying)};
            if(fail)throw new ChartEditException("INJECTED_VIEW","模拟投影已完成但发布失败");
        }
    }
    void ValidateDesktop(M11.Chart c,Frame state){
        if(c.Info.Format!=family||c.SongId!=song||c.Difficulty!=difficulty||c.Info.Hash!=state.Key.Hash||
           c.Physical.Length!=state.Items.Length || c.Info.UnmatchedMasks!=0)
            throw new InvalidDataException("独立桌面模型回读不一致");
        foreach(var i in state.Items){
            var n=c.Physical[i.Index];
            if(n.Tick!=i.Tick||n.X!=i.X||n.Width!=i.Width || i.Reference is {} r &&
                 ((int)n.Kind!=r.Short.Type || n.Axis!=0 || n.Height!=8))
                throw new InvalidDataException("原对象映射不符 "+i.Location);
        }
    }
    void Expect(RevisionKey k){
        if(frame.Key!=k)throw new ChartEditException("STALE","文档或修订已更换，请重新选取");
    }
    internal long Snap(double raw,int divisions){
        if(!double.IsFinite(raw)||raw<0||raw>1_000_000_000||divisions<0)throw new ChartEditException("BOUNDS","吸附参数越界");
        var v=GridDensity.Snap(clock,raw,divisions);
        if(v<0 || v>1_000_000_000)throw new ChartEditException("BOUNDS","吸附结果越界");
        return v;
    }
    internal void Apply(RevisionKey key,params Op[] ops){
        lock(gate){
            Expect(key);
            if(ops==null || ops.Length==0)throw new ChartEditException("EMPTY","命令组为空");
            var batch=ops.ToArray();
            if(batch.Any(x=>x==null))throw new ChartEditException("EMPTY","操作为空");
            var changes=batch.Select(op=>new Change(op.Target?.Index??-1,op.Target?.Short,op.After)).ToArray();
            if(frame.Layout!="B"&&frame.Items.Length+changes.Count(c=>c.Before==null)-changes.Count(c=>c.After==null)==0)
                throw new ChartEditException("NO_TEMPLATE","不能直接擦除全部物件。空白起稿可逐步撤销至初始状态。");
            Commit(key,"edit",changes,batch);
        }
    }
    void Commit(RevisionKey key,string mode,Change[] changes,Op[] batch){
        if(ledger.Count!=key.Revision)throw new InvalidDataException("历史序号不连续");
        ledger.EnsureCapacity(checked(ledger.Count+1));
        var pending=new Publication(frame,saved,mode,changes,failPublication,replaying);
        session.Commit(key,mode,batch,pending);
        // The prepared record and list capacity are already allocated. Do not
        // project, parse, notify observers or run user code after publication.
        ledger.Add(pending.Record);
        frame=pending.Next;
    }
    internal void Undo(RevisionKey key){lock(gate){Expect(key);Commit(key,"undo",[],[]);}}
    internal void Redo(RevisionKey key){lock(gate){Expect(key);Commit(key,"redo",[],[]);}}
    internal void Exclusive(Action body){lock(gate)body();}
    // Detect reverse lock order before joining an asynchronous checkpoint worker.
    internal bool IsExclusive=>Monitor.IsEntered(gate);
    internal void Inject(int operation){lock(gate)session.FailAfter(operation);}
    internal void InjectPublication(bool fail){lock(gate)failPublication=fail;}
    internal void MarkSaved(RevisionKey expected){lock(gate){Expect(expected);frame=frame with{Dirty=false};saved=expected.Hash;}}
    internal Entry[] History(){lock(gate)return ledger.Select(x=>x with{Changes=x.Changes.ToArray()}).ToArray();}
    internal byte[] Snapshot(RevisionKey expected){lock(gate){Expect(expected);return session.Snapshot();}}
    bool replaying;
    internal void Replay(Entry e){
        lock(gate){
            var k=frame.Key;
            static ChartEditException Bad()=>new("REPLAY","日志序号、动作、原对象或摘要不符");
            if(e==null||e.Revision!=k.Revision+1||e.Before!=k.Hash||e.After is not {Length:64}||e.Changes==null||
               e.After.Any(c=>c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
                throw Bad();
            var list=e.Changes.ToArray();
            Op Bind(Change c){
                if(c==null)throw Bad();
                if(c.Index==-1&&c.Before==null&&c.After!=null)return Op.Add(c.After);
                if((uint)c.Index>=(uint)frame.Items.Length||frame.Items[c.Index].Reference is not {} r||r.Short!=c.Before)throw Bad();
                return c.After==null?Op.Drop(r):Op.Edit(r,c.After);
            }
            session.RequireResult(e.After);
            replaying=true;
            try{
                switch(e.Mode){
                    case "edit" when list.Length>0:Apply(k,list.Select(Bind).ToArray());break;
                    case "undo" when list.Length==0:Undo(k);break;
                    case "redo" when list.Length==0:Redo(k);break;
                    default:throw Bad();
                }
            }finally{replaying=false;session.RequireResult(null);}
        }
    }
    internal void SaveTo(FileStream stream, RevisionKey expected){
        lock(gate){
            Expect(expected);
            LabFiles.CheckHandle(stream);
            session.SaveFixture(stream,expected);
            stream.Position=0;
            var bytes=new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            if(Convert.ToHexStringLower(SHA256.HashData(bytes))!=expected.Hash)throw new IOException("落盘摘要不一致");
            if(frame.Items.IsEmpty)CheckBlank(bytes,frame);
            else ValidateDesktop(M11.Chart.Parse(bytes),frame);
            stream.Position=0;
        }
    }
}
