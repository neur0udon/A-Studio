using System.Globalization;
using System.Text.RegularExpressions;
namespace AStudio;

// Keep damaged evidence in place. A rescue gets a fresh Vault identity and
// a separate acknowledgement even when recovered bytes equal the seed.
internal sealed class Rescue : IDisposable
{
    internal sealed record Observation(string File,string? SHA256,string? Error);
    internal sealed record Report(string Track,string Layout,string SourceSHA256,string FirstCommit,
        int VerifiedFrom,int VerifiedThrough,string BaselineSHA256,int LocalRevision,string LocalSHA256,
        int UnknownFrom,int? UnknownThrough,ImmutableArray<Observation> External,string Notice);
    sealed record Branch(string Track,string Checkpoint,Report Report);
    sealed record Receipt(string BranchSHA256,int Generation,string CommitSHA256);
    readonly Vault vault;
    readonly Branch branch;
    Receipt? confirmed;
    internal Document Doc=>vault.Doc;
    internal Report Evidence=>branch.Report;
    internal bool NeedsSave=>Volatile.Read(ref confirmed)==null||Doc.View.Dirty;
    string Index=>Path.Combine(Dir(vault),"rescue.json");
    string Acknowledgement=>Path.Combine(Dir(vault),"confirmed.json");
    static string Dir(Vault v)=>Path.GetDirectoryName(v.CurrentFile)!;
    static int Number(Vault v)=>int.Parse(Path.GetFileName(v.CommitFile).AsSpan(7,8),CultureInfo.InvariantCulture);
    static ChartEditException Invalid()=>new("RESCUE","恢复来源、分叉检查点或确认记录无法核实");
    static byte[] Read(string path){
        LabFiles.GuardFile(path);
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw Invalid();
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        LabFiles.CheckHandle(f);
        if(f.Length is <1 or >VaultFiles.Limit)throw Invalid();
        var data=new byte[(int)f.Length];f.ReadExactly(data);return data;
    }
    static string Digest(string path)=>LabFiles.Digest(Read(path));
    static T Decode<T>(string path) where T:class{
        var raw=Read(path);
        T value;
        try{value=JsonSerializer.Deserialize<T>(raw,LabFiles.Json)??throw Invalid();}
        catch(JsonException){throw Invalid();}
        if(!raw.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(value,LabFiles.Json)))throw Invalid();
        return value;
    }
    static FileStream Pin(string path,byte[] expected,bool moving=false){
        LabFiles.GuardFile(path);
        var file=new FileStream(path,FileMode.Open,FileAccess.Read,moving?FileShare.Read|FileShare.Delete:FileShare.Read);
        try{
            LabFiles.CheckHandle(file);
            if(!Read(path).AsSpan().SequenceEqual(expected))throw Invalid();
            return file;
        }catch{file.Dispose();throw;}
    }
    static void Publish<T>(string path,T data){
        string tmp=Path.Combine(Path.GetDirectoryName(path)!,$"pending-{Guid.NewGuid():N}.json");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(data,LabFiles.Json);
        LabFiles.Write(tmp,data);
        using var frozen=Pin(tmp,bytes,true);
        File.Move(tmp,path,false);
        if(!Read(path).AsSpan().SequenceEqual(bytes))throw Invalid();
    }
    static string At(Document d,int revision)=>revision==0?d.SourceHash:d.History()[revision-1].After;
    static Report Capture(Vault original){
        if(!original.RecoveryOnly)throw Invalid();
        var frame=original.Doc.View;
        var prefix=original.VerifyPrefix();
        var last=prefix.Revision;
        var baseline=At(original.Doc,last);
        var folder=Dir(original);
        if(prefix.Chart!=baseline||prefix.Generation!=Number(original))throw Invalid();
        var tail=ImmutableArray.CreateBuilder<Observation>();
        // Hash only actual generated filenames. Never resolve paths, trust
        // revisions or execute operations from an unverified manifest.
        foreach(var path in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal)){
            var name=Path.GetFileName(path);
            var m=Regex.Match(name,@"\A(?:commit-([0-9]{8})\.json|v([0-9]{8})-[a-f0-9]{32}\.(?:mgxc|journal\.json))\z");
            if(!m.Success||int.Parse(m.Groups[1].Value+m.Groups[2].Value,CultureInfo.InvariantCulture)<=Number(original))continue;
            try{tail.Add(new(name,Digest(path),null));}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or ChartEditException){
                tail.Add(new(name,null,e.GetType().Name));
            }
        }
        return new(Path.GetFileName(folder),frame.Layout,original.Doc.SourceHash,prefix.First,0,last,
            baseline,frame.Key.Revision,frame.Key.Hash,checked(last+1),null,tail.ToImmutable(),original.Notice);
    }
    internal static Report Inspect(Vault original){
        Report? report=null;original.Doc.Exclusive(()=>report=Capture(original));return report!;
    }
    internal static Rescue Fork(Vault original,string track)=>new(original,track,true);
    internal static Rescue Open(Vault original,string track)=>new(original,track,false);
    Rescue(Vault original,string track,bool create){
        VaultFiles.Identifier(track);
        if(!original.RecoveryOnly)throw Invalid();
        // Validate the complete accepted prefix before creating a single file.
        // Take one immutable view even when local changes follow the last valid
        // checkpoint. Never replay an entry from the rejected tail.
        Report source=null!;Frame frame=null!;Entry[] history=[];
        original.Doc.Exclusive(()=>{
            source=Capture(original);
            frame=original.Doc.View;
            history=original.Doc.History();
        });
        var root=Path.Combine(Dir(original),"rescue");
        LabFiles.GuardFolder(Dir(original));
        if(create)Directory.CreateDirectory(root);
        LabFiles.GuardFolder(root);
        var bytes=LabFiles.Source(original.Doc.View.Layout);
        vault=create?Vault.Create(root,track,bytes):Vault.Open(root,track,bytes);
        try{
            if(create){
                foreach(var e in history)Doc.Replay(e);
                if(Doc.View.Key.Hash!=source.LocalSHA256||Doc.View.Key.Revision!=source.LocalRevision||
                   Doc.View.UndoCount!=frame.UndoCount||Doc.View.RedoCount!=frame.RedoCount)throw Invalid();
                vault.Checkpoint();
                branch=new(track,Digest(vault.CommitFile),source);
                Publish(Index,branch);
            }else{
                branch=Decode<Branch>(Index);
                var r=branch.Report;
                if(vault.RecoveryOnly||branch.Track!=track||Number(vault)<2||r==null)throw Invalid();
                var checkpoint=vault.VerifyArchive(2);
                if(branch.Checkpoint!=checkpoint.Marker||checkpoint.Revision<source.VerifiedThrough||
                   r.LocalRevision!=checkpoint.Revision||r.LocalSHA256!=checkpoint.Chart||
                   r.Track!=source.Track||r.Layout!=source.Layout||r.SourceSHA256!=source.SourceSHA256||
                   r.FirstCommit!=source.FirstCommit||r.VerifiedFrom!=0||r.VerifiedThrough!=source.VerifiedThrough||
                   r.UnknownFrom!=source.UnknownFrom||r.UnknownThrough!=null||r.BaselineSHA256!=source.BaselineSHA256||
                   At(Doc,r.VerifiedThrough)!=r.BaselineSHA256||r.External.IsDefault||string.IsNullOrEmpty(r.Notice))
                    throw Invalid();
                var replay=Doc.History();
                for(int i=0;i<source.VerifiedThrough;i++){
                    if((history[i] with{Changes=replay[i].Changes})!=replay[i]||
                       !history[i].Changes.SequenceEqual(replay[i].Changes))throw Invalid();
                }
                if(Path.Exists(Acknowledgement)){
                    if(Directory.Exists(Acknowledgement))throw Invalid();
                    var receipt=Decode<Receipt>(Acknowledgement);
                    if(receipt.BranchSHA256!=Digest(Index)||receipt.Generation<3||receipt.Generation>Number(vault)||
                       receipt.CommitSHA256!=vault.VerifyArchive(receipt.Generation).Marker)throw Invalid();
                    confirmed=receipt;
                }else if(!r.External.SequenceEqual(source.External)||r.Notice!=source.Notice)throw Invalid();
            }
        }catch{vault.Dispose();throw;}
    }
    internal string Save(RevisionKey key){
        string file="";
        Doc.Exclusive(()=>{
            if(Doc.View.Key!=key)throw new ChartEditException("STALE","恢复副本已切换或修订过期");
            var bytes=JsonSerializer.SerializeToUtf8Bytes(branch,LabFiles.Json);
            using var indexPin=Pin(Index,bytes);
            using var receiptPin=confirmed is {} ack?Pin(Acknowledgement,JsonSerializer.SerializeToUtf8Bytes(ack,LabFiles.Json)):null;
            if(confirmed==null&&Path.Exists(Acknowledgement))throw Invalid();
            file=vault.Save();
            if(confirmed==null){
                var receipt=new Receipt(LabFiles.Digest(bytes),Number(vault),Digest(vault.CommitFile));
                Publish(Acknowledgement,receipt);
                Volatile.Write(ref confirmed,receipt);
            }
        });
        return file;
    }
    public void Dispose()=>vault.Dispose();
}
