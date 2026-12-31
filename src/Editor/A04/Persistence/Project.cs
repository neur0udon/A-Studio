using System.Security.Cryptography;
namespace AStudio;

// The roster is immutable. Each difficulty owns its append-only commits.
// A stored path is evidence only: no path from JSON is passed to File.*.
internal sealed class Project : IDisposable
{
    internal sealed record Track(string Id,string Layout);
    internal enum Leave { Cancel,Checkpoint,Save }
    sealed record Slot(Track Track,string Format,string Origin,string SHA256,string FirstCommit);
    sealed record Manifest(int Schema,string Local,Slot[] Tracks);
    readonly object gate=new();
    readonly string root;
    readonly Dictionary<string,byte[]> seeds=new(StringComparer.Ordinal);
    readonly FileStream lease;
    readonly Dictionary<string,Vault.Stamp> heads=new(StringComparer.Ordinal);
    readonly Manifest roster;
    Vault vault;
    string active;
    bool disposed;

    internal ImmutableArray<Track> Tracks=>[..roster.Tracks.Select(s=>s.Track)];
    internal Document Doc {get{lock(gate){Alive();return vault.Doc;}}}
    internal string Active {get{lock(gate){Alive();return active;}}}
    internal int DurableFor(Document bound){
        lock(gate){
            if(disposed||vault.Doc!=bound)throw new ChartEditException("STALE","定时任务对应的难度已关闭");
            return vault.DurableRevision;
        }
    }
    internal int DurableRevision {get{lock(gate){Alive();return vault.DurableRevision;}}}
    internal string CurrentFile {get{lock(gate){Alive();return vault.CurrentFile;}}}
    internal string JournalFile {get{lock(gate){Alive();return vault.JournalFile;}}}
    internal void FlushCurrent(Document bound){
        lock(gate){
            Alive();
            if(vault.Doc!=bound)throw new ChartEditException("STALE","定时任务对应的难度已关闭");
            if(vault.DurableRevision==bound.View.Key.Revision)return;
            using var pin=Check(null);
            vault.FlushBackground();
            heads[active]=State(vault);
        }
    }
    internal static Project Create(string root,Func<string,byte[]> source,params Track[] tracks)=>
        new(root,source,tracks.ToArray());
    internal static Project Open(string root,Func<string,byte[]> source)=>new(root,source,null);
    static ChartEditException Conflict()=>new("EXTERNAL","工程目录、固定模板或难度版本已改变，未覆盖，请重新打开");
    static void Validate(Track[] tracks){
        if(tracks.Length is <1 or >32)throw new ChartEditException("TRACK","工程需要 1–32 个实验难度");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var t in tracks){
            if(t==null||!names.Add(VaultFiles.Identifier(t.Id)))throw new ChartEditException("TRACK","难度名为空或重复");
            _=LabFiles.SeedHash(t.Layout);
        }
    }
    static FileStream Handle(string path,FileMode mode,FileAccess access,FileShare share){
        LabFiles.GuardFile(path);
        var f=new FileStream(path,mode,access,share);
        try{LabFiles.CheckHandle(f);return f;}
        catch{f.Dispose();throw;}
    }
    string Local=>Path.GetRelativePath(LabFiles.RunRoot,root);
    string Index=>Path.Combine(root,"project.json");
    void Prepare(Track[] tracks,Func<string,byte[]> supplier){
        foreach(var t in tracks){
            var bytes=supplier(t.Layout)?.ToArray();
            if(bytes==null||LabFiles.Digest(bytes)!=LabFiles.SeedHash(t.Layout))
                throw new ChartEditException("SOURCE","难度模板布局或指纹不符");
            seeds.Add(t.Id,bytes);
        }
    }
    static Slot Describe(Track t,Vault.Stamp head){
        string folder="track-"+t.Id;
        return new(t,t.Layout=="B"?"MGXC/4":"MGCF0/V2",folder+"/origin.mgxc",LabFiles.SeedHash(t.Layout),head.First);
    }
    void CheckFolders(Track[] tracks){
        var folders=Directory.EnumerateFileSystemEntries(root,"track-*").Select(Path.GetFileName).Order(StringComparer.Ordinal);
        if(!folders.SequenceEqual(tracks.Select(t=>"track-"+t.Id).Order(StringComparer.Ordinal)))throw Conflict();
    }
    static Vault.Stamp State(Vault v){
        if(v.RecoveryOnly)throw Conflict();
        // Vault verifies every origin, marker and payload under the same fence.
        // Do not combine the result with separate, potentially later disk reads.
        return v.VerifyArchive();
    }
    // project.lock pins the exact bytes of the only accepted roster. It is
    // never reused for a different project or edited after the initial commit.
    byte[] ReadIndex(){
        using var f=Handle(Index,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(f.Length is <1 or >65536||lease.Length!=32)throw Conflict();
        var bytes=new byte[(int)f.Length];f.ReadExactly(bytes);
        Span<byte> hash=stackalloc byte[32];lease.Position=0;lease.ReadExactly(hash);
        if(!hash.SequenceEqual(SHA256.HashData(bytes)))throw Conflict();
        return bytes;
    }
    void Publish(byte[] bytes){
        var pending=Path.Combine(root,$"project-{Guid.NewGuid():N}.tmp");
        using(var f=Handle(pending,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
            f.Write(bytes);f.Flush(true);
        }
        using var pin=Handle(pending,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        var hash=SHA256.HashData(bytes);
        if(!SHA256.HashData(pin).AsSpan().SequenceEqual(hash)||lease.Length!=0)throw Conflict();
        lease.Write(hash);lease.Flush(true);
        File.Move(pending,Index,false);
        if(!ReadIndex().AsSpan().SequenceEqual(bytes))throw Conflict();
    }
    Project(string path,Func<string,byte[]> supplier,Track[]? requested){
        root=Path.TrimEndingDirectorySeparator(path);
        if(root!=Path.GetFullPath(root))throw new ChartEditException("PATH","工程必须使用规范绝对目录");
        LabFiles.GuardFolder(root);
        ArgumentNullException.ThrowIfNull(supplier);
        bool create=requested!=null;
        if(requested!=null){
            Validate(requested);
            if(Directory.EnumerateFileSystemEntries(root).Any())throw Conflict();
            // Obtain independent pinned copies for every slot before the first
            // CreateNew. Never ask the supplier twice for a preflighted slot.
            Prepare(requested,supplier);
            LabFiles.GuardFolder(root);
            if(Directory.EnumerateFileSystemEntries(root).Any())throw Conflict();
        }
        lease=Handle(Path.Combine(root,"project.lock"),create?FileMode.CreateNew:FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        Vault? first=null;
        try{
            byte[]? raw=create?null:ReadIndex();
            var tracks=requested;
            if(raw!=null){
                var manifest=JsonSerializer.Deserialize<Manifest>(raw);
                if(manifest?.Tracks is not {Length:>=1 and <=32} || manifest.Tracks.Any(s=>s==null))throw Conflict();
                tracks=manifest.Tracks.Select(s=>s.Track).ToArray();
                Validate(tracks);
                CheckFolders(tracks);
                Prepare(tracks,supplier);
            }
            var slots=new List<Slot>();
            foreach(var t in tracks!){
                var v=create?Vault.Create(root,t.Id,seeds[t.Id]):Vault.Open(root,t.Id,seeds[t.Id]);
                first??=v;
                try{
                    var head=State(v);
                    slots.Add(Describe(t,head));
                    heads.Add(t.Id,head);
                }
                finally{if(v!=first)v.Dispose();}
            }
            roster=new(1,Local,slots.ToArray());
            var expected=JsonSerializer.SerializeToUtf8Bytes(roster);
            CheckFolders(tracks!);
            if(create)Publish(expected);
            else if(!raw!.AsSpan().SequenceEqual(expected)||!ReadIndex().AsSpan().SequenceEqual(expected))throw Conflict();
            vault=first!;active=roster.Tracks[0].Track.Id;
        }catch{first?.Dispose();lease.Dispose();throw;}
    }
    void Alive()=>ObjectDisposedException.ThrowIf(disposed,this);
    FileStream Check(RevisionKey? expected){
        Alive();
        if(expected!=null&&vault.Doc.View.Key!=expected)throw new ChartEditException("STALE","难度或修订已切换");
        var pin=Handle(Index,FileMode.Open,FileAccess.Read,FileShare.Read);
        try{
            if(!ReadIndex().AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(roster))||
               heads[active]!=State(vault))throw Conflict();
            CheckFolders(Tracks.ToArray());
            return pin;
        }catch{pin.Dispose();throw;}
    }
    string Store(RevisionKey key,Func<Vault,string> action){
        lock(gate){
            string file="";
            vault.Doc.Exclusive(()=>{
                using var pin=Check(key);file=action(vault);heads[active]=State(vault);
            });
            return file;
        }
    }
    internal string Save(RevisionKey expected)=>Store(expected,v=>v.Save());
    internal string Checkpoint(RevisionKey expected)=>Store(expected,v=>v.Checkpoint());
    internal string Export(string stem,RevisionKey expected)=>Store(expected,v=>v.Export(stem));
    internal bool Switch(string id,RevisionKey expected,Leave leave){
        lock(gate){
            Alive();
            if(leave==Leave.Cancel)return false;
            if(leave is not (Leave.Save or Leave.Checkpoint))throw new ArgumentOutOfRangeException(nameof(leave));
            var slot=roster.Tracks.SingleOrDefault(s=>s.Track.Id==id)??throw new ChartEditException("TRACK","没有这个难度");
            vault.Doc.Exclusive(()=>{
                using var pin=Check(expected);
                if(active==id)return;
                // Never call external suppliers from inside the transition lock.
                var next=Vault.Open(root,id,seeds[id]);
                try{
                    var nextHead=State(next);
                    if(Describe(slot.Track,nextHead)!=slot||nextHead!=heads[id])throw Conflict();
                    using var targetPin=next.PinArchive();
                    if(leave==Leave.Save)Save(expected);
                    else if(vault.DurableRevision!=expected.Revision)Checkpoint(expected);
                    vault.Dispose();vault=next;active=id;
                }catch{next.Dispose();throw;}
            });
            return true;
        }
    }
    // Lifetime management only. The caller chooses save, checkpoint or cancel.
    public void Dispose(){lock(gate){if(disposed)return;disposed=true;vault.Dispose();lease.Dispose();}}
}
