namespace AStudio;

// One exclusive desk, fixed templates and independently pinned sample archives. Neither the desk
// header nor a slot receipt supplies a pathname to the file system.
internal sealed partial class DeskStore : IDisposable
{
    sealed record Slot(Vault Vault,FileStream Receipt,byte[] Identity) : IDisposable {
        internal bool Changed {
            get {
                var f=Vault.Doc.View;
                return f.Dirty || f.Key.Revision!=Vault.DurableRevision;
            }
        }
        public void Dispose(){try{Vault.Dispose();}finally{Receipt.Dispose();}}
    }

    readonly object gate=new();
    readonly string root;
    readonly FileStream lease;
    readonly byte[] header;
    readonly SortedDictionary<string,Slot> opened=new(StringComparer.Ordinal);
    bool disposed;

    readonly string? draftId;
    // The desktop now has one format. Preserve the old store header so
    // existing binary work and the multi-format regression fixtures can reopen.
    internal bool BinaryOnly {get;init;}
    bool Supported(string id)=>!BinaryOnly||id=="B"||DeskSeeds.IsCopy(id)&&id[0]=='B';
    void CheckFormat(string id){
        if(!Supported(id))throw Conflict("请使用原版本打开这份旧谱");
    }
    internal DeskStore(string directory):this(directory,null,false){}
    internal DeskStore(string directory,string? id,bool preparing){
        draftId=id;
        root=Path.TrimEndingDirectorySeparator(directory);
        if(root!=Path.GetFullPath(root))throw new IOException("工作台需使用规范绝对目录");
        LabFiles.GuardFolder(root);
        var lockPath=Path.Combine(root,"desk.lock");
        bool fresh=!Path.Exists(lockPath);
        if(fresh&&id!=null&&!preparing)throw Conflict("命名草稿缺少工作台标识");
        if(fresh&&Directory.EnumerateFileSystemEntries(root).Any())throw Conflict("缺少工作台标识，保留已有目录");
        header=JsonSerializer.SerializeToUtf8Bytes(new{
            Schema=1, Local=Path.GetRelativePath(LabFiles.RunRoot,root),
            B=LabFiles.SeedHash("B"),T=LabFiles.SeedHash("T"),G=LabFiles.SeedHash("G")
        });
        LabFiles.GuardFile(lockPath);
        lease=new FileStream(lockPath,fresh?FileMode.CreateNew:FileMode.Open,FileAccess.ReadWrite,FileShare.None,1);
        try{
            LabFiles.CheckHandle(lease);
            if(fresh){lease.Write(header);lease.Flush(true);}
            VerifyBytes(lease,header);
        }catch{lease.Dispose();throw;}
    }

    static ChartEditException Conflict(string detail)=>new("EXTERNAL",detail+"，没有覆盖已有文件");
    static void VerifyBytes(FileStream file,byte[] expected){
        LabFiles.CheckHandle(file);
        if(file.Length!=expected.Length)throw Conflict("工作台标识长度不符");
        var actual=new byte[expected.Length];
        file.Position=0;file.ReadExactly(actual);
        if(!actual.AsSpan().SequenceEqual(expected))throw Conflict("工作台或难度来源已变化");
    }
    void Alive()=>ObjectDisposedException.ThrowIf(disposed,this);

    internal bool HasUnsaved {
        get{lock(gate){Alive();return opened.Values.Any(s=>s.Changed);}}
    }

    internal Document Open(string layout)=>OpenCore(layout,null);
    Document OpenCore(string layout,DeskSeeds.SourcePlan? offered,string? first=null,LibraryId? required=null,
                      Action<Document>? prepareBlank=null,Action<Document>? beforeRegister=null){
        lock(gate){
            Alive();
            CheckFormat(layout);
            bool custom=DeskSeeds.IsCopy(layout);
            if(beforeRegister!=null&&(offered==null||draftId!=null||prepareBlank!=null||offered.Id!=layout))
                throw Conflict("起稿预检与登记状态不一致");
            if(custom&&(!AllowInbox||offered!=null&&offered.Id!=layout))throw Conflict("起始副本与工作台不符");
            if(prepareBlank!=null&&(!custom||offered?.Objects!=0||opened.ContainsKey(layout)||first!=null||required!=null))
                throw Conflict("空白起点已登记");
            if(!custom)_=DeskSeeds.Pin(layout);
            if(opened.TryGetValue(layout,out var cached)){
                if(custom){
                    VerifyBytes(lease,header);
                    VerifyBytes(cached.Receipt,cached.Identity);
                    var stamp=cached.Vault.VerifyArchive();
                    if(required!=null)Match(stamp,cached.Vault.Doc,required);
                }
                return cached.Vault.Doc;
            }
            VerifyBytes(lease,header);
            string folder=Path.Combine(root,"track-"+layout);
            string receipt=Path.Combine(root,"opened-"+layout+".json");
            LabFiles.GuardFile(receipt);
            bool exists=Path.Exists(folder);
            if(first!=null? !custom||offered==null||!Directory.Exists(folder)||Path.Exists(receipt)
                :exists!=Path.Exists(receipt)||exists&&(!Directory.Exists(folder)||!File.Exists(receipt)))
                throw Conflict(layout+" 的历史目录与登记信息不匹配");
            if(prepareBlank!=null&&exists)throw Conflict("空白起点已存在");
            if(exists)LabFiles.GuardFolder(folder);
            if(custom){
                if(exists)LoadCopy(folder,layout);
                else if(offered==null)throw Conflict("副本登记不存在，请从起稿窗口重新预检");
            }
            string source=DeskSeeds.Pin(layout);
            if(offered!=null&&offered.Hash!=source)throw Conflict("来源摘要与起稿预检不同");
            byte[] seed=DeskSeeds.Open(layout);
            var v=prepareBlank!=null?Vault.NewBlank(root,layout,seed,prepareBlank):
                !exists&&beforeRegister!=null?Vault.CreateForImport(root,layout,seed,beforeRegister):draftId==null
                ?(exists?Vault.Open(root,layout,seed):Vault.Create(root,layout,seed))
                :Vault.ForDraft(root,layout,seed,!exists,DeskDraft.Owner(draftId,layout));
            FileStream? pin=null;
            try{
                if(v.RecoveryOnly)throw new ChartEditException("RECOVERY",layout+" · "+v.Notice);
                using var held=v.PinArchive();
                var stamp=v.VerifyArchive();
                if(required!=null)Match(stamp,v.Doc,required);
                var identity=new{Schema=1,Layout=layout,Source=source,First=stamp.First};
                var bytes=JsonSerializer.SerializeToUtf8Bytes(identity,LabFiles.Json);
                if(first!=null){
                    if(FirstCommit(v,folder,source)!=first)throw Conflict("预检后首代内容发生变化");
                    var before=v.Doc.View;
                    beforeRegister?.Invoke(v.Doc);
                    if(!ReferenceEquals(before,v.Doc.View)||FirstCommit(v,folder,source)!=first)
                        throw Conflict("准备登记时首代内容发生变化");
                    if(offered!.Objects==0)RequireBlankFirst(layout);
                }
                if(!exists||first!=null)LabFiles.Write(receipt,identity);
                pin=new FileStream(receipt,FileMode.Open,FileAccess.Read,FileShare.Read,1);
                VerifyBytes(pin,bytes);
                opened.Add(layout,new(v,pin,bytes));
                return v.Doc;
            }catch{pin?.Dispose();v.Dispose();throw;}
        }
    }

    internal void Save(string layout){
        lock(gate){
            Alive();_=DeskSeeds.Pin(layout);
            if(!opened.TryGetValue(layout,out var slot))
                throw new ChartEditException("NOT_OPEN",layout+" 尚未打开");
            Commit([new(layout,slot)]);
        }
    }
    // Record the point at which the most recent desk-wide transaction failed.
    // An individual save must never masquerade as a clean desk-wide check.
    string? lastFailure;
    internal sealed record SaveIssue(string? Failed,string[] Waiting,bool Current){
        internal string Detail=>(Failed==null?"":$"上次全量失败 {Failed}  ·  ")+$"待保存 {(Waiting.Length==0?"无":string.Join("、",Waiting))}";
    }
    internal SaveIssue ReviewSave(string id,Document expected){
        lock(gate){
            Alive();
            return new(lastFailure,opened.Where(p=>p.Value.Changed).Select(p=>p.Key).ToArray(),
                lastFailure!=null&&opened.TryGetValue(id,out var s)&&ReferenceEquals(s.Vault.Doc,expected)&&s.Changed);
        }
    }
    internal void SaveCurrent(string id,Document expected,RevisionKey displayed){
        lock(gate){
            Alive();
            if(lastFailure==null||!opened.TryGetValue(id,out var slot)||!ReferenceEquals(slot.Vault.Doc,expected)
               ||expected.View.Key!=displayed)throw new ChartEditException("STALE","当前稿或显示的修订已变，请重新核对");
            if(!slot.Changed)throw new ChartEditException("CLEAN","当前稿没有待保存的修订");
            // Reuse the complete single-slot preflight, including the desk header.
            Save(id);
            if(slot.Changed)throw new IOException("当前稿仍有修订等待保存");
        }
    }
    // Once a history is large, read and hash its committed versions off the UI
    // thread. No writes happen until the owner checks the entire group again.
    internal sealed class ArchiveReview816:IDisposable{
        readonly Dictionary<Vault,IDisposable> checkedFiles=[];
        readonly CancellationTokenSource stop=new();
        readonly Task read;
        string? failed;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? error;
        bool disposed;
        internal bool Ready=>read.IsCompleted;
        internal ArchiveReview816((string Name,Vault Vault,Func<CancellationToken,IDisposable> Pin)[] plan){
            read=Task.Run(()=>{
                foreach(var item in plan){
                    try{checkedFiles.Add(item.Vault,item.Pin(stop.Token));}
                    catch(OperationCanceledException)when(stop.IsCancellationRequested){return;}
                    catch(Exception e)when(e is not OutOfMemoryException){
                        failed=item.Name;
                        error=System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e);
                        return;
                    }
                }
            });
        }
        internal void Finish(ref string stage){
            ObjectDisposedException.ThrowIf(disposed,this);
            read.GetAwaiter().GetResult();
            if(failed!=null)stage=failed;
            error?.Throw();
        }
        internal IDisposable Take(Vault vault){
            if(!Ready||disposed)throw new InvalidOperationException("历史核验尚未完成或已经结束");
            if(checkedFiles.TryGetValue(vault,out var pin)){
                bool valid=vault.BindArchive816(pin);
                checkedFiles.Remove(vault);
                if(valid)return pin;
                pin.Dispose();
            }
            return vault.PinArchive();
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;
            stop.Cancel();
            // No continuation can publish a write or retain a desk after close.
            try{read.GetAwaiter().GetResult();}
            finally{
                foreach(var handle in checkedFiles.Values)handle.Dispose();
                checkedFiles.Clear();stop.Dispose();
            }
        }
    }
    internal ArchiveReview816? BeginReview816(){
        lock(gate){
            Alive();
            // Short histories fit in the normal synchronous checkpoint.
            if(opened.Values.Sum(s=>s.Vault.ArchiveSize816)<16)return null;
            return new(opened.Select(p=>(p.Key,p.Value.Vault,p.Value.Vault.PlanArchive816())).ToArray());
        }
    }
    internal void SaveAll()=>SavePrepared816(null);
    internal void SavePrepared816(ArchiveReview816? review){
        lock(gate){
            Alive();
            string stage="工作台标识";
            try{
                review?.Finish(ref stage);
                Commit(opened.ToArray(),id=>stage=id,review);
                lastFailure=null;
            }
            catch{lastFailure=stage;throw;}
        }
    }
    internal DeskRescueExport.Result Rescue(string exports,PathBook? active=null){
        lock(gate){
            Alive();
            // Use only the frames already loaded in this window. Reopening a
            // damaged receipt here would prevent recovery from a storage fault.
            var docs=opened.Select(p=>(Track:p.Key,Doc:p.Value.Vault.Doc)).ToArray();
            return DeskRescueExport.Save(exports,docs,active);
        }
    }

    // Preflight every selected archive before publishing any one of them.
    // Commits have independent on-disk identities. If the medium fails halfway,
    // the completed prefix stays valid and callers get the exact retry scope.
    void Commit(KeyValuePair<string,Slot>[] slots,Action<string>? inspect=null,ArchiveReview816? review=null){
        VerifyBytes(lease,header);
        var pins=new List<IDisposable>(slots.Length);
        try{
            foreach(var (name,s) in slots){
                inspect?.Invoke(name);
                VerifyBytes(s.Receipt,s.Identity);
                pins.Add(review?.Take(s.Vault)??s.Vault.PinArchive());
            }
            var saved=new List<string>(slots.Length);
            for(int i=0;i<slots.Length;i++){
                var (name,s)=slots[i];
                if(!s.Changed)continue;
                inspect?.Invoke(name);
                try{
                    s.Vault.SavePinned(pins[i]);
                    saved.Add(name);
                }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ChartEditException){
                    var done=saved.Count==0?"无":string.Join("、",saved);
                    var pending=string.Join("、",slots.Where(p=>p.Value.Changed).Select(p=>p.Key));
                    throw new IOException($"{name} 保存失败。已提交 {done}。待重试 {pending}。{e.Message}",e);
                }
            }
        }finally{
            for(int i=pins.Count-1;i>=0;i--)pins[i].Dispose();
        }
    }

    // The host chooses whether to save or discard on close.
    public void Dispose(){
        lock(gate){
            if(disposed)return;
            disposed=true;
            try{foreach(var s in opened.Values)s.Dispose();}
            finally{lease.Dispose();}
        }
    }
}
