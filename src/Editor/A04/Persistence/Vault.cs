using System.Text.Json.Serialization;
using static AStudio.VaultFiles;
namespace AStudio;

// A commit is append-only. A version or journal without a matching new commit
// is evidence of interrupted work, never an implicit new head.
internal sealed partial class Vault : IDisposable
{
    sealed record Owner(int Schema,Guid Id,string Track,string Local,string Layout,string Source);
    sealed record Commit(Guid Owner,int Generation,Guid Token,string Parent,int Revision,
        string Hash,string Journal,int SavedRevision,string SavedHash);
    sealed record Envelope<T>(T Data,string SHA256);
    static readonly JsonSerializerOptions Format=new(){
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        Converters={new JsonStringEnumConverter<Variant>(allowIntegerValues:false)}
    };
    static byte[] Encode<T>(T value)=>JsonSerializer.SerializeToUtf8Bytes(value,Format);
    internal static int EntryBytes(Entry entry)=>Encode(entry).Length;
    static byte[] Seal<T>(T value)=>Encode(new Envelope<T>(value,Digest(Encode(value))));
    static T Decode<T>(byte[] bytes) where T:class {
        var value=JsonSerializer.Deserialize<T>(bytes,Format);
        if(value==null || !Encode(value).AsSpan().SequenceEqual(bytes))throw Invalid();
        return value;
    }
    static T Unseal<T>(byte[] bytes) where T:class {
        var e=Decode<Envelope<T>>(bytes);
        if(e.Data==null||e.SHA256!=Digest(Encode(e.Data)))throw Invalid();
        return e.Data;
    }
    static InvalidDataException Invalid()=>new("实验工程身份、日志、版本或回读不一致");
    static string Marker(int generation)=>$"commit-{generation:D8}.json";
    static string Stem(Commit c)=>$"v{c.Generation:D8}-{c.Token:N}";
    static string ChartName(Commit c)=>Stem(c)+".mgxc";
    static string LogName(Commit c)=>Stem(c)+".journal.json";
    const string Origin="origin.mgxc";

    readonly VaultFiles files;
    readonly Owner owner;
    readonly List<(Commit Version,string Digest)> markers=[];
    Commit? head;
    bool disposed,writing;
    internal Document Doc {get;private set;}
    internal string CurrentFile=>files.At(ChartName(head!));
    internal string JournalFile=>files.At(LogName(head!));
    internal string CommitFile=>files.At(Marker(head!.Generation));
    internal int DurableRevision=>Volatile.Read(ref head)?.Revision??-1;
    internal int DurableFor(Document bound){
        if(Volatile.Read(ref disposed)||Doc!=bound)
            throw new ChartEditException("STALE","定时任务对应的文档已关闭");
        return DurableRevision;
    }
    internal int Replayed {get;private set;}
    internal bool RecoveryOnly {get;private set;}
    internal string Notice {get;private set;}="";
    internal Action<string,string>? Inject {get;set;}

    internal static Vault Create(string root,string track,byte[] source)=>new(root,track,source,true);
    internal static Vault Open(string root,string track,byte[] source)=>new(root,track,source,false);
    internal static Vault ForDraft(string root,string track,byte[] input,bool create,Guid expectedOwner)=>
        new(root,track,input,create,expectedOwner);
    internal static Vault NewBlank(string root,string track,byte[] input,Action<Document> prepare)=>
        new(root,track,input,true,prepareBlank:prepare);
    internal static Vault CreateForImport(string root,string track,byte[] input,Action<Document> stage)=>
        new(root,track,input,true,prepareImport:stage);
    Vault(string root,string track,byte[] input,bool create,Guid? expectedOwner=null,Action<Document>? prepareBlank=null,
          Action<Document>? prepareImport=null){
        byte[] source=input.ToArray();
        Doc=Document.Working(source);
        if(!DeskSeeds.Allows(track,Doc.View.Layout,Doc.SourceHash))
            throw new ChartEditException("SOURCE","起始副本与验证过的模板或来源不一致");
        if(prepareBlank!=null){
            if(!create||expectedOwner!=null||!DeskSeeds.IsCopy(track)||!BlankSeed.TryRead(source,out _,out _))throw Invalid();
            prepareBlank(Doc);
        }
        // The new input route can fail to load. Stage it while this candidate
        // is private and before VaultFiles creates even a directory or owner.
        if(prepareImport!=null){
            if(!create||expectedOwner!=null||prepareBlank!=null)throw Invalid();
            var before=Doc.View;
            prepareImport(Doc);
            if(!ReferenceEquals(before,Doc.View))throw Invalid();
        }
        files=new VaultFiles(root,track,create);
        try{
            var scope=Path.GetRelativePath(LabFiles.RunRoot,files.DirectoryPath);
            var profile=new Owner(1,expectedOwner??Guid.NewGuid(),track,scope,Doc.View.Layout,Doc.SourceHash);
            if(create){
                owner=profile;
                files.InitOwner(Seal(owner));
                var key=Doc.View.Key;
                files.Publish(Origin,owner.Source,s=>Doc.SaveTo(s,key));
                Save();
            }else{
                owner=Unseal<Owner>(files.Owner());
                if(owner.Id==Guid.Empty || (expectedOwner.HasValue&&owner.Id!=expectedOwner.Value)||owner!=(profile with{Id=owner.Id}))
                    throw new ChartEditException("SOURCE","工程、难度、布局或源指纹与预期不同");
                if(!files.Read(Origin,owner.Source).AsSpan().SequenceEqual(source))throw Invalid();
                Recover(source);
                // Recheck the accepted prefix as one pinned set. An old generation
                // may have changed after its own read while later records replayed.
                _=VerifyPrefix();
            }
        }catch{files.Dispose();throw;}
    }
    string[] ManifestNames()=>Directory.GetFileSystemEntries(files.DirectoryPath,"commit-*.json")
        .Select(p=>Path.GetFileName(p)!).Order(StringComparer.Ordinal).ToArray();
    string Previous=>markers.Count==0?Digest(Seal(owner)):markers[^1].Digest;

    // The candidate is private until the constructor returns. Replay just the
    // suffix after proving the entire prefix matches the previous journal.
    void ReplayTail(Commit c,Entry[] entries){
        int start=Doc.View.Key.Revision;
        if(c.SavedRevision==start)Doc.MarkSaved(Doc.View.Key);
        for(int j=start;j<entries.Length;j++){
            Doc.Replay(entries[j]);Replayed++;
            if(j+1==c.SavedRevision)Doc.MarkSaved(Doc.View.Key);
        }
        var frame=Doc.View;
        var saved=c.SavedRevision==0?owner.Source:entries[c.SavedRevision-1].After;
        if(frame.Key.Hash!=c.Hash || frame.Key.Revision!=c.Revision || frame.Layout!=owner.Layout ||
           saved!=c.SavedHash || frame.Dirty!=(saved!=c.Hash))throw Invalid();
    }

    void Recover(byte[] source){
        var names=ManifestNames();
        if(names.Length==0)throw new InvalidDataException("没有完整的已提交版本");
        Entry[] accepted=[];
        for(int i=0;i<names.Length;i++){
            try{
                if(names[i]!=Marker(i+1))throw Invalid();
                var bytes=files.Read(names[i]);
                var c=Unseal<Commit>(bytes);
                if(c.Owner!=owner.Id||c.Generation!=i+1||c.Token==Guid.Empty||c.Parent!=Previous||
                    c.Revision<0||c.SavedRevision<0||c.SavedRevision>c.Revision||
                    i==0 && (c.Revision!=0||c.Hash!=owner.Source))throw Invalid();
                var entries=Decode<Entry[]>(files.Read(LogName(c),c.Journal));
                if(entries.Length!=c.Revision)throw Invalid();
                if(head is {} prev && (c.Revision<prev.Revision ||
                    Digest(Encode(entries[..prev.Revision]))!=prev.Journal ||
                    c.SavedRevision!=c.Revision && c.SavedRevision!=prev.SavedRevision))throw Invalid();
                var chart=files.Read(ChartName(c),c.Hash);
                // No surviving short row means the text bytes alone cannot
                // distinguish ten from eleven columns. Demand source + replay.
                string layout=new Document(chart).View.Layout;
                if(layout!=owner.Layout && !(layout=="V2" && owner.Layout is "T" or "G"))throw Invalid();
                ReplayTail(c,entries);
                DeskSeeds.VerifyWorking(owner.Track,chart,Doc.View);
                accepted=entries;head=c;markers.Add((c,Digest(bytes)));
            }catch(Exception ex) when(head!=null && ex is IOException or UnauthorizedAccessException or
                   InvalidDataException or ChartEditException or JsonException or ArgumentException or OverflowException or FormatException){
                // Even if the bad commit had a valid initial suffix, discard all
                // of it, including any undo/redo stack and saved-state changes.
                Doc=Document.Working(source);
                ReplayTail(head,accepted);
                RecoveryOnly=true;
                Notice=$"第 {i+1} 份提交无法验证，已停在最后完整修订 r{DurableRevision}。其余 {names.Length-i} 份未采用，请另存恢复副本。{ex.Message}";
                break;
            }
        }
        if(Doc.View.Dirty&&!RecoveryOnly)
            Notice=$"已恢复到检查点 r{DurableRevision}，仍有未显式保存的更改";
    }
    void Idle(){
        ObjectDisposedException.ThrowIf(disposed,this);
        if(writing)throw new ChartEditException("BUSY","此难度有一份修订正在落盘，完成后可重试");
    }
    static bool SamePrefix(Entry[] prior,Entry[] live){
        if(live.Length<prior.Length)return false;
        for(int i=0;i<prior.Length;i++){
            var p=prior[i];var q=live[i];
            if(p.Revision!=q.Revision||p.Mode!=q.Mode||p.Before!=q.Before||p.After!=q.After||
                !p.Changes.AsSpan().SequenceEqual(q.Changes))return false;
        }
        return true;
    }
    void CheckState(RevisionKey key,bool export=false,Entry[]? prefix=null){
        ObjectDisposedException.ThrowIf(disposed,this);
        if(RecoveryOnly&&!export)throw new ChartEditException("RECOVERY","只读恢复，仅允许导出到新实验副本");
        // The ledger is append-only even on undo and on a new edit branch.
        // A background flush may finish a verified prefix of this exact document.
        // Explicit saves and exports always require the exact displayed revision.
        var frame=Doc.View;
        if(Doc.SourceHash!=owner.Source||frame.Layout!=owner.Layout||frame.Key!=key &&
            (prefix==null||frame.Key.Document!=key.Document||frame.Key.Revision<=key.Revision||
             !SamePrefix(prefix,Doc.History())))
            throw new ChartEditException("STALE","保存期间修订或布局已改变");
        if(!files.Owner().AsSpan().SequenceEqual(Seal(owner)))throw Invalid();
        if(!RecoveryOnly&&!ManifestNames().SequenceEqual(Enumerable.Range(1,markers.Count).Select(Marker)))
            throw new ChartEditException("EXTERNAL","版本清单已在外部更改");
    }
    // Hold source, committed manifests and every payload for the entire final
    // transition. The label, timestamp and byte count alone are never trusted.
    // A desk-wide transaction already holds these files read-only. Reuse
    // that exact snapshot once, only while its leases and identity are live.
    sealed class Fence(Vault vault,Document document,RevisionKey? key,int generation):IDisposable {
        internal readonly List<FileStream> Handles=[];
        bool used,closed;
        internal bool Bind(Vault owner,RevisionKey revision){
            if(used||closed||key!=null||!ReferenceEquals(vault,owner)||!ReferenceEquals(document,owner.Doc)||
                generation!=owner.markers.Count)return false;
            key=revision;
            return true;
        }
        internal void Claim(Vault owner,RevisionKey revision){
            if(used||closed||!ReferenceEquals(vault,owner)||!ReferenceEquals(document,owner.Doc)||
               key!=revision||generation!=owner.markers.Count||Handles.Count!=1+3*generation||
               Handles.Any(handle=>!handle.CanRead))throw Invalid();
            used=true;
        }
        public void Dispose(){closed=true;foreach(var s in Handles)s.Dispose();}
    }
    Fence Freeze(RevisionKey key,bool export=false,Entry[]? prefix=null){
        CheckState(key,export,prefix);
        return ReadArchive816(Doc,key,markers,default);
    }
    Fence ReadArchive816(Document doc,RevisionKey? key,IReadOnlyList<(Commit Version,string Digest)> versions,
        CancellationToken stop){
        var fence=new Fence(this,doc,key,versions.Count);
        try{
            stop.ThrowIfCancellationRequested();
            fence.Handles.Add(files.Guard(Origin,owner.Source));
            foreach(var (h,digest) in versions){
                stop.ThrowIfCancellationRequested();
                fence.Handles.Add(files.Guard(Marker(h.Generation),digest));
                fence.Handles.Add(files.Guard(ChartName(h),h.Hash));
                stop.ThrowIfCancellationRequested();
                fence.Handles.Add(files.Guard(LogName(h),h.Journal));
            }
            return fence;
        }catch{fence.Dispose();throw;}
    }
    internal sealed record Stamp(int Generation,int Revision,string First,string Marker,string Chart,string Journal);
    internal Stamp VerifyArchive(int? generation=null)=>Verify(generation,false);
    internal Stamp VerifyPrefix()=>Verify(null,true);
    internal IDisposable PinArchive(){
        Fence? pin=null;
        Doc.Exclusive(()=>{Idle();pin=Freeze(Doc.View.Key);});
        return pin!;
    }
    internal int ArchiveSize816=>markers.Count;
    // Capture under the desk lock. The worker only touches immutable names,
    // digests and read-only handles. No document lock or UI callback on that thread.
    internal Func<CancellationToken,IDisposable> PlanArchive816(){
        var bound=Doc;
        var versions=markers.ToArray();
        return stop=>ReadArchive816(bound,null,versions,stop);
    }
    internal bool BindArchive816(IDisposable prepared){
        if(prepared is not Fence fence)return false;
        bool accepted=false;
        Doc.Exclusive(()=>{
            Idle();
            var key=Doc.View.Key;
            // Uncommitted edits may have advanced while reading. Only bind to
            // the current frame of the same document and immutable archive.
            if(!fence.Bind(this,key))return;
            CheckState(key);
            accepted=true;
        });
        return accepted;
    }
    Stamp Verify(int? generation,bool allowRecovery){
        Stamp? verified=null;
        Doc.Exclusive(()=>{
            Idle();
            using var freeze=Freeze(Doc.View.Key,allowRecovery);
            int n=generation??markers.Count;
            if(n<1||n>markers.Count)throw Invalid();
            var (version,digest)=markers[n-1];
            verified=new(n,version.Revision,markers[0].Digest,digest,version.Hash,version.Journal);
        });
        return verified!;
    }
    internal string Save()=>Store(true,false);
    internal string SavePinned(IDisposable archive)=>Store(true,false,archive as Fence??throw Invalid());
    internal string Checkpoint()=>Store(false,false);
    internal void FlushIfDirty()=>Store(false,true);
    // Capture an immutable candidate under the document lock. All disk work,
    // independent parsing and readback use a private session on the caller's
    // worker. No UI callback participates in serialization or publication.
    internal void FlushBackground(){
        (Frame Frame,Entry[] History,byte[] Bytes)? frozen=null;
        Doc.Exclusive(()=>{
            Idle();
            if(RecoveryOnly)throw new ChartEditException("RECOVERY","只读恢复禁止自动保存");
            var key=Doc.View.Key;
            if(key.Revision==DurableRevision)return;
            frozen=(Doc.View,Doc.History(),Doc.Snapshot(key));
            writing=true;
        });
        if(frozen is not {} work)return;
        try{
            var candidate=new Document(work.Bytes);
            var c=candidate.View;
            if(c.Key.Hash!=work.Frame.Key.Hash||
                c.Layout!=owner.Layout&&!(c.Layout=="V2"&&owner.Layout is "T" or "G"))throw Invalid();
            PublishVersion(false,work.Frame,work.History,candidate);
        }finally{Doc.Exclusive(()=>writing=false);}
    }
    string Store(bool explicitSave,bool skipDurable,Fence? archive=null){
        string path="";
        Doc.Exclusive(()=>{
            Idle();
            var key=Doc.View.Key;
            if(skipDurable && !RecoveryOnly && key.Revision==DurableRevision)return;
            writing=true;
            try{path=PublishVersion(explicitSave,Doc.View,Doc.History(),null,archive);}
            finally{writing=false;}
        });
        return path;
    }
    string PublishVersion(bool explicitSave,Frame frame,Entry[] history,Document? snapshot,Fence? archive=null){
        var key=frame.Key;
        var prefix=snapshot==null?null:history;
        using var freeze=archive==null?Freeze(key,prefix:prefix):null;
        if(archive!=null){
            if(!explicitSave||snapshot!=null)throw Invalid();
            archive.Claim(this,key);
            CheckState(key);
        }
        if(history.Length!=key.Revision || head is {} old &&
           (key.Revision<old.Revision||Digest(Encode(history[..old.Revision]))!=old.Journal))throw Invalid();
        var log=Encode(history);
        if(log.Length>Limit)throw new IOException("实验日志超出读取上限");
        bool mark=explicitSave||head==null;
        var c=new Commit(owner.Id,checked(markers.Count+1),Guid.NewGuid(),Previous,key.Revision,key.Hash,
                Digest(log),mark?key.Revision:head!.SavedRevision,mark?key.Hash:head!.SavedHash);
        string chart=ChartName(c),journal=LogName(c),marker=Marker(c.Generation);
        Inject?.Invoke("before-chart",files.At(chart));
        var serializer=snapshot??Doc;
        var candidateKey=snapshot?.View.Key??key;
        // Check the same immutable, source-backed frame as recovery. A raw
        // reparse cannot distinguish an authored stack from protected input.
        if(DeskSeeds.IsSample(owner.Track))
            DeskSeeds.VerifyWorking(owner.Track,serializer.Snapshot(candidateKey),frame);
        files.Publish(chart,key.Hash,s=>serializer.SaveTo(s,candidateKey));
        Inject?.Invoke("after-chart",files.At(chart));
        files.Publish(journal,log);
        Inject?.Invoke("after-log",files.At(journal));
        using var version=files.Guard(chart,key.Hash);
        using var logged=files.Guard(journal,c.Journal);
        var stamp=Seal(c);
        files.Publish(marker,stamp,()=>{
            Inject?.Invoke("before-commit",files.At(marker));
            CheckState(key,prefix:prefix);
        });
        markers.Add((c,Digest(stamp)));Volatile.Write(ref head,c);
        if(explicitSave)Doc.MarkSaved(key);
        return files.At(chart);
    }
    internal string Export(string stem){
        string name="export-"+Identifier(stem)+".mgxc";
        Doc.Exclusive(()=>{
            Idle();
            var key=Doc.View.Key;
            using var freeze=Freeze(key,true);
            files.Publish(name,key.Hash,s=>Doc.SaveTo(s,key),()=>{
                Inject?.Invoke("before-export",files.At(name));
                CheckState(key,true);
            });
        });
        return files.At(name);
    }
    public void Dispose()=>Doc.Exclusive(()=>{
        if(disposed)return;
        Idle();
        Volatile.Write(ref disposed,true);files.Dispose();
    });
}
