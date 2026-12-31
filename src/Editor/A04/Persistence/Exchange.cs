using System.Text.Json.Serialization;
namespace AStudio;

// Local round trip only. Both operations require the issuing Vault. A bare
// chart, a caller-supplied path or JSON with a different owner cannot enter.
internal static class Exchange
{
    // A package may describe an older, intact generation. A delayed UI
    // decision must still refer to the same source session and durable head.
    internal sealed record Inspection(string Name,string Layout,RevisionKey SourceKey,Vault.Stamp SourceHead,
        Vault.Stamp Snapshot,string MetadataSHA256,int Undo,int Redo);
    sealed record Package(int Schema,string Local,string Name,string Layout,string Source,
        Vault.Stamp Stamp,int Undo,int Redo,Entry[] History);
    sealed record Verified(Inspection Offer,Package Packet,byte[] Chart,byte[] Seed);
    static readonly JsonSerializerOptions Format=new(){
        AllowDuplicateProperties=false,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        Converters={new JsonStringEnumConverter<Variant>(allowIntegerValues:false)}
    };
    static byte[] Encode<T>(T value)=>JsonSerializer.SerializeToUtf8Bytes(value,Format);
    static ChartEditException Invalid()=>new("EXCHANGE","同格式副本、导出来源、版本或历史无法核实");
    static ChartEditException Stale()=>new("STALE","导入预检后来源或副本发生变化，请重新检查");
    static string Folder(Vault v)=>Path.GetDirectoryName(v.CurrentFile)!;
    static string Local(Vault v)=>Path.GetRelativePath(LabFiles.RunRoot,Folder(v));
    static string Prefix(Vault v,string name)=>Path.Combine(Folder(v),"export-"+VaultFiles.Identifier(name));
    static FileStream Pin(string path,bool move=false){
        LabFiles.GuardFile(path);
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw Invalid();
        var f=new FileStream(path,FileMode.Open,FileAccess.Read,move?FileShare.Read|FileShare.Delete:FileShare.Read);
        try{
            LabFiles.CheckHandle(f);
            if(f.Length is <1 or >VaultFiles.Limit)throw Invalid();
            return f;
        }catch{f.Dispose();throw;}
    }
    static byte[] Read(FileStream f){
        byte[] bytes=new byte[(int)f.Length];f.Position=0;f.ReadExactly(bytes);return bytes;
    }
    static void Publish(string path,byte[] bytes){
        var folder=Path.GetDirectoryName(path)!;
        var tmp=Path.Combine(folder,$"pending-{Guid.NewGuid():N}.json");
        LabFiles.GuardFile(tmp);
        using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
            LabFiles.CheckHandle(f);f.Write(bytes);f.Flush(true);
        }
        using var held=Pin(tmp,true);
        if(!Read(held).AsSpan().SequenceEqual(bytes))throw Invalid();
        File.Move(tmp,path,false);
        using var check=Pin(path);
        if(!Read(check).AsSpan().SequenceEqual(bytes))throw Invalid();
    }
    static void Replay(Document document,Package p){
        foreach(var entry in p.History)document.Replay(entry);
        var frame=document.View;
        if(frame.Layout!=p.Layout||frame.Key.Hash!=p.Stamp.Chart||frame.Key.Revision!=p.Stamp.Revision||
           frame.UndoCount!=p.Undo||frame.RedoCount!=p.Redo)throw Invalid();
    }
    static byte[] Verify(Vault v,string name,Package p,byte[] chart,Vault.Stamp head){
        if(v.RecoveryOnly||p.Schema!=1||p.Local!=Local(v)||p.Name!=name||p.Layout!=v.Doc.View.Layout||
           p.Source!=v.Doc.SourceHash||p.Stamp==null||p.History==null||p.Stamp.Revision!=p.History.Length||
           p.Undo<0||p.Redo<0||(long)p.Undo+p.Redo>p.History.Length||
           p.Stamp.Generation<1||p.Stamp.Generation>head.Generation||p.Stamp.First!=head.First||
           p.Stamp.Revision>head.Revision||p.Stamp!=(p.Stamp.Generation==head.Generation?head:v.VerifyArchive(p.Stamp.Generation))||
           p.Stamp.Chart!=LabFiles.Digest(chart)||p.Stamp.Journal!=LabFiles.Digest(Encode(p.History)))throw Invalid();
        var history=v.Doc.History();
        if(history.Length<p.History.Length||!Encode(history[..p.History.Length]).AsSpan().SequenceEqual(Encode(p.History)))
            throw Invalid();
        var layout=new Document(chart).View.Layout;
        if(layout!=p.Layout&&!(layout=="V2"&&p.Layout is "T" or "G"))throw Invalid();
        var seed=LabFiles.Source(p.Layout);
        Replay(Document.Working(seed),p);
        return seed;
    }
    static Verified Check(Vault v,string name,FileStream snapshot,FileStream metadata,Inspection? expected){
        var key=v.Doc.View.Key;
        var head=v.VerifyArchive();
        if(expected!=null&&(expected.SourceKey!=key||expected.SourceHead!=head||expected.Name!=name))throw Stale();
        var raw=Read(metadata);
        Package p;
        try{p=JsonSerializer.Deserialize<Package>(raw,Format)??throw Invalid();}
        catch(JsonException error){throw new ChartEditException("EXCHANGE","导出票据格式不完整或不兼容",error);}
        if(!Encode(p).AsSpan().SequenceEqual(raw))throw Invalid();
        var chart=Read(snapshot);
        var seed=Verify(v,name,p,chart,head);
        var offer=new Inspection(name,p.Layout,key,head,p.Stamp,LabFiles.Digest(raw),p.Undo,p.Redo);
        if(expected!=null&&offer!=expected)throw Stale();
        return new(offer,p,chart,seed);
    }
    internal static Inspection Inspect(Vault original,string name){
        var prefix=Prefix(original,name);
        Inspection? result=null;
        original.Doc.Exclusive(()=>{
            if(original.RecoveryOnly)throw Invalid();
            using var snapshot=Pin(prefix+".mgxc");
            using var metadata=Pin(prefix+".exchange.json");
            result=Check(original,name,snapshot,metadata,null).Offer;
        });
        return result!;
    }
    internal static string Export(Vault original,string name,RevisionKey expected){
        string prefix=Prefix(original,name),sidecar=prefix+".exchange.json";
        original.Doc.Exclusive(()=>{
            var frame=original.Doc.View;
            if(frame.Key!=expected)throw new ChartEditException("STALE","导出对应的修订已过期");
            if(original.RecoveryOnly)throw Invalid();
            if(Path.Exists(prefix+".mgxc")||Path.Exists(sidecar))throw new IOException("同名副本已经存在");
            // Persist this exact prefix without marking the working copy saved.
            original.FlushIfDirty();
            // Retain the immutable archive through publication of the second
            // file. An exported chart alone is never an importable package.
            using var archive=original.PinArchive();
            var packet=new Package(1,Local(original),name,frame.Layout,original.Doc.SourceHash,
                original.VerifyArchive(),frame.UndoCount,frame.RedoCount,original.Doc.History());
            var metadata=Encode(packet);
            if(metadata.Length>VaultFiles.Limit)throw Invalid();
            using var chart=Pin(original.Export(name));
            Verify(original,name,packet,Read(chart),original.VerifyArchive());
            Publish(sidecar,metadata);
        });
        return prefix+".mgxc";
    }
    internal static Vault Import(Vault original,string name,string newTrack,Inspection? expected=null){
        VaultFiles.Identifier(newTrack);
        var prefix=Prefix(original,name);
        Vault? result=null;
        original.Doc.Exclusive(()=>{
            if(original.RecoveryOnly)throw Invalid();
            if(expected!=null&&(expected.SourceKey!=original.Doc.View.Key||expected.Name!=name))throw Stale();
            using var archive=original.PinArchive();
            using var snapshot=Pin(prefix+".mgxc");
            using var metadata=Pin(prefix+".exchange.json");
            var validated=Check(original,name,snapshot,metadata,expected);
            var packet=validated.Packet;
            // No destination is created until source, history and snapshot agree.
            var root=Path.Combine(Folder(original),"imports");
            Directory.CreateDirectory(root);LabFiles.GuardFolder(root);
            var copy=Vault.Create(root,newTrack,validated.Seed);
            try{
                Replay(copy.Doc,packet);
                copy.Checkpoint();
                using var destination=copy.PinArchive();
                using var disk=Pin(copy.CurrentFile);
                if(!Read(disk).AsSpan().SequenceEqual(validated.Chart))throw Invalid();
                if(original.VerifyArchive()!=validated.Offer.SourceHead||original.Doc.View.Key!=validated.Offer.SourceKey)
                    throw Stale();
                Publish(Path.Combine(Folder(copy),"import.json"),Encode(new{
                    packet.Schema,packet.Local,packet.Name,packet.Layout,packet.Source,packet.Stamp,
                    MetadataSHA256=validated.Offer.MetadataSHA256,Destination=copy.VerifyArchive()
                }));
                result=copy;
            }catch{copy.Dispose();throw;}
        });
        return result!;
    }
}
