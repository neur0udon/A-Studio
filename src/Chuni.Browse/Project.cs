using System.Security.Cryptography;
using System.Text.Json;
using static M11.WorkDocument;
namespace M11;

public sealed record Track(Guid Id,string Name,string Song,string Difficulty,string Format,string Source,string Original,
                           string File,long Revision,string Hash,string References);
public sealed partial class Project : IDisposable
{
    sealed record Manifest(int Schema,Guid ProjectId,long Generation,Track[] Tracks,string Checksum="");
    sealed record Links(string? Origin,string? Audio,string[] ProtectedOrigins);
    sealed record Position(Guid Project,Guid Track,string Hash,View View,string? Audio);
    static readonly JsonSerializerOptions Pretty=new(){WriteIndented=true};
    static byte[] Json<T>(T value)=>JsonSerializer.SerializeToUtf8Bytes(value,Pretty);
    static string Hash(byte[] bytes)=>Convert.ToHexStringLower(SHA256.HashData(bytes));
    static T Decode<T>(byte[] bytes)=>JsonSerializer.Deserialize<T>(bytes)??throw new InvalidDataException("缺少工程记录");
    static byte[] Read(string file){
        using var stream=ReadLocked(file);
        if(stream.Length>128*1024*1024)throw new InvalidDataException("文件超出工程读取上限");
        var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);return bytes;
    }
    static string SourceOf(Guid id)=>$"sources/{id:N}.mgxc";
    static string Version(Guid id,long rev)=>$"charts/{id:N}/r{rev:D12}-{Guid.NewGuid():N}.mgxc";
    static bool ValidVersion(Track t){
        string prefix=$"charts/{t.Id:N}/r{t.Revision:D12}-";
        return t.Revision>=0 && t.File.StartsWith(prefix,StringComparison.Ordinal) &&
            t.File.EndsWith(".mgxc",StringComparison.Ordinal) && t.File.Length==prefix.Length+37 &&
            Guid.TryParseExact(t.File[prefix.Length..^5],"N",out _);
    }
    static Manifest Parse(byte[] data){
        var m=Decode<Manifest>(data);
        if(m.Schema!=1 || m.ProjectId==Guid.Empty || m.Generation<1 || m.Tracks.Length is 0 or >256 ||
           m.Checksum!=Hash(Json(m with{Checksum=""})) || m.Tracks.Select(t=>t.Id).Distinct().Count()!=m.Tracks.Length ||
           m.Tracks.Any(t=>t.Id==Guid.Empty || t.Source!=SourceOf(t.Id) || !ValidVersion(t) ||
               t.Format is not ("MGCF0/V2" or "MGXC/4") || t.Original.Length!=64 || t.Hash.Length!=64 || t.References.Length!=64))
            throw new InvalidDataException("工程清单校验失败，禁止覆盖");
        return m;
    }
    string At(string rel){
        var file=Path.GetFullPath(rel.Replace('/',Path.DirectorySeparatorChar),Root);
        if(!Under(file,Root))throw new IOException("非工程路径");
        Local(file);return file;
    }
    static readonly string[] Folders=["sources","charts","exports",".editor",".editor/sessions",".editor/logs",
        ".editor/checkpoints",".editor/cache",".editor/inputs",".editor/previous"];
    readonly IDisposable pin;
    readonly FileStream writer;
    readonly List<IDisposable> pins=[];
    Manifest manifest=new(1,Guid.NewGuid(),0,[]);
    string? expected;
    bool disposed;
    public string Root {get;}
    public string Exports=>At("exports");
    public IReadOnlyList<Track> Tracks=>Array.AsReadOnly(manifest.Tracks);
    public Track Current {get;private set;}=null!;
    public WorkDocument Document {get;private set;}=null!;
    public Opened Item {get;private set;}=null!;
    public bool PreviousOnly {get;private set;}
    public string Notice {get;private set;}="";
    public string? Origin {get;private set;}
    public string? Error=>log?.Error;
    internal Action<string,string>? Inject;
    internal void Fault(string phase,string path)=>Inject?.Invoke(phase,path);
    Project(string root,bool fresh){
        Root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        Local(Root);
        if(Protected(Root,Path.Combine(AppContext.BaseDirectory,"placeholder")))
            throw new IOException("不能在应用或封版工程内写入");
        for(var dir=Directory.GetParent(Root);dir!=null;dir=dir.Parent)
            if(File.Exists(Path.Combine(dir.FullName,"project.json")))throw new IOException("不能嵌套工程");
        if(fresh)NewFolder(Root);
        pin=PinLocal(Root);
        try{
            foreach(string rel in Folders){
                string dir=At(rel);if(fresh)NewFolder(dir);
                pins.Add(PinLocal(dir));
            }
            var name=At(".editor/writer.lock");
            try{writer=new FileStream(name,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
            catch(IOException ex){throw new IOException("工程正被另一实例占用或无法加锁",ex);}
            VerifyIdentity(writer);
        }catch{writer?.Dispose();foreach(var h in pins)h.Dispose();pin.Dispose();throw;}
    }
    void Atomic(string path,byte[] data,string? prior=null,string? backup=null,Action? before=null){
        string dir=Path.GetDirectoryName(path)!;
        using var handle=PinLocal(dir);
        string temp=Path.Combine(dir,"."+Guid.NewGuid().ToString("N")+".tmp");
        Local(path);
        bool created=false;
        try{
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;VerifyIdentity(f);f.Write(data);f.Flush(true);
            }
            if(!Read(temp).AsSpan().SequenceEqual(data))throw new IOException("事务回读失败");
            before?.Invoke();
            if(prior==null)File.Move(temp,path,false);
            else{
                using var guard=ReadLocked(path,true);
                if(Digest(guard)!=prior)throw new IOException("清单或会话已被外部修改，拒绝覆盖");
                if(backup!=null && Path.Exists(backup))throw new IOException("备份路径冲突");
                File.Replace(temp,path,backup);
            }
        }finally{try{if(created)File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    void CheckManifest(){
        if(disposed)throw new ObjectDisposedException(nameof(Project));
        if(PreviousOnly)throw new IOException("上次有效清单仅供恢复，请另建工程保留副本");
        var path=At("project.json");
        if(expected==null?Path.Exists(path):Hash(Read(path))!=expected)
            throw new IOException("工程清单已在外部更改，请重开或另建工程保留本地版本");
    }
    void Commit(Track[] tracks,Action confirm){
        var next=new Manifest(1,manifest.ProjectId,checked(manifest.Generation+1),tracks);
        next=next with{Checksum=Hash(Json(next))};
        var data=Json(next);Parse(data);
        string path=At("project.json");
        Atomic(path,data,expected,expected==null?null:At($".editor/previous/g{manifest.Generation:D12}-{Guid.NewGuid():N}.json"),
            ()=>{Fault("before-manifest",path);CheckManifest();confirm();});
        expected=Hash(data);manifest=next;
    }
    public static Project Create(string parent,Opened item,string? folder=null)=>CreateInternal(parent,item,folder,[]);
    static Project CreateInternal(string parent,Opened item,string? folder,string[] protectedOrigins){
        Local(Path.GetFullPath(parent));Local(item.Source);
        if(Protected(parent,item.Source))throw new IOException("请在原谱和封版工程以外建立独立目录");
        folder??="Chuni-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6];
        if(folder!=Path.GetFileName(folder) || folder is "." or ".." or "")throw new IOException("工程名称无效");
        using var h=PinLocal(Path.GetFullPath(parent));
        var p=new Project(Path.Combine(parent,folder),true);
        try{var t=p.Import(item,protectedOrigins);p.Attach(t.Id,item.View);return p;}
        catch{p.Dispose();throw;}
    }
    public static Project Open(string root,Guid? track=null,bool previous=false){
        var p=new Project(root,false);
        try{
            if(previous){
                p.PreviousOnly=true;
                foreach(var file in Directory.GetFiles(p.At(".editor/previous"),"g*.json").OrderDescending()){
                    try{
                        var old=Parse(Read(file));
                        foreach(var t in old.Tracks)p.Load(t);
                        p.manifest=old;break;
                    }catch(Exception){continue;}
                }
                if(p.manifest.Generation==0)throw new IOException("没有完整可读的旧清单");
                p.Notice="上次有效清单 · 仅可另建工程恢复，当前工程未覆盖";
            }else{
                var bytes=Read(p.At("project.json"));p.manifest=Parse(bytes);p.expected=Hash(bytes);
            }
            Guid id=track??p.manifest.Tracks[0].Id;
            if(track==null && !previous && File.Exists(p.At(".editor/sessions/last.json"))){
                try{var pos=Decode<Position>(Read(p.At(".editor/sessions/last.json")));
                    if(pos.Project==p.manifest.ProjectId && p.manifest.Tracks.Any(t=>t.Id==pos.Track))id=pos.Track;
                }catch{p.Notice+=" 末次难度记录异常，已回到首个难度";}
            }
            if(track==null && !previous){
                // An interrupted difficulty takes precedence over the last clean exit.
                var pending=p.manifest.Tracks.Select(t=>(t.Id,File:p.At($".editor/sessions/{t.Id:N}.active")))
                    .Where(x=>File.Exists(x.File)).OrderByDescending(x=>File.GetLastWriteTimeUtc(x.File)).ToArray();
                if(pending.Length>0)id=pending[0].Id;
                if(pending.Length>1)p.Notice+=" 还有其他中断的难度，请逐一切换核对。";
            }
            foreach(var t in p.manifest.Tracks)if(t.Id!=id){
                p.Load(t);p.Input(t.Id);
            }
            p.Attach(id);return p;
        }catch{p.Dispose();throw;}
    }
    WorkDocument Load(Track t){
        var path=At(t.Source);var orig=Chart.Parse(Read(path),out _);
        if(orig.Info.Hash!=t.Original || orig.Info.Format!=t.Format || orig.SongId!=t.Song || orig.Difficulty!=t.Difficulty)
            throw new InvalidDataException("原始快照指纹或难度异常");
        return new(path,orig,Read(At(t.File)),t.Revision,t.Hash);
    }
    Links Input(Guid id){
        var raw=Read(At($".editor/inputs/{id:N}.json"));
        if(Hash(raw)!=manifest.Tracks.Single(t=>t.Id==id).References)throw new IOException("原谱路径记录已在外部更改");
        var data=Decode<Links>(raw);
        foreach(var path in data.ProtectedOrigins)Local(path);
        if(data.Origin!=null){Local(data.Origin);if(Under(Root,Path.GetDirectoryName(data.Origin)!))throw new IOException("工程位于原谱目录内");}
        return data;
    }
    Track Import(Opened item,string[] protectedOrigins){
        CheckManifest();Local(item.Source);
        if(Protected(Root,item.Source) || Under(item.Source,Root))throw new IOException("工程与原谱目录必须分开");
        if(Tracks.Any(x=>x.Original==item.Chart.Info.Hash))throw new IOException("此谱已在工程中");
        var doc=new WorkDocument(item);
        using var original=ReadLocked(doc.Source);
        var chart=doc.Chart;var id=Guid.NewGuid();
        var references=Json(new Links(item.Source,item.LinkedAudio,[..protectedOrigins.Append(item.Source).Distinct(StringComparer.OrdinalIgnoreCase)]));
        var t=new Track(id,Path.GetFileName(item.Source),chart.SongId,chart.Difficulty,chart.Info.Format,
            SourceOf(id),chart.Info.Hash,Version(id,0),0,chart.Info.Hash,Hash(references));
        NewFolder(At($"charts/{id:N}"));
        void Check(){
            if(Digest(original)!=t.Original)throw new IOException("原谱指纹已变化");
        }
        doc.Publish(At(t.Source),Check,true);
        doc.Publish(At(t.File),Check);
        Atomic(At($".editor/inputs/{id:N}.json"),references);
        Commit([..manifest.Tracks,t],()=>{Check();if(manifest.Tracks.Length!=0)Verify();Load(t);});
        return t;
    }
    public Track Add(Opened item){
        Track? result=null;
        Document.Exclusive(()=>{Verify();result=Import(item,[]);});
        return result!;
    }
    public void Verify(){
        CheckManifest();
        void Check(string path,string hash,Chart? baseline){
            using var f=ReadLocked(path);
            if(Digest(f)!=hash){
                var detail=baseline!=null?Document.CompareExternal(path,baseline):"指纹变化";
                throw new IOException($"外部冲突 · {Path.GetFileName(path)} · {detail}。请重开或另建工程保留本地修改。");
            }
        }
        foreach(var t in manifest.Tracks){
            Check(At(t.Source),t.Original,t==Current?Document.Original:null);
            Check(At(t.File),t.Hash,t==Current?savedChart:null);
            var from=Input(t.Id).Origin;
            if(t==Current && from!=Origin)throw new IOException("外部原谱引用已变更");
            if(from!=null && File.Exists(from))Check(from,t.Original,t==Current?Document.Original:null);
        }
    }
    Chart savedChart=null!;
    internal void CheckExport(string name){
        Verify();
        if(Under(name,Root) && !Under(name,Exports))throw new IOException("工程内只可导出到 exports");
        foreach(var t in manifest.Tracks)
            if(Input(t.Id).ProtectedOrigins.Any(src=>Protected(Path.GetDirectoryName(name)!,src)))
                throw new IOException("请选择原谱以外的独立目录");
    }
    public void Save(){
        Document.Exclusive(()=>{
            Flush();Verify();
            var d=Document;long rev=d.Revision;var current=Current;var hash=d.Chart.Info.Hash;
            if(!d.Dirty && current.Revision==rev)return;
            var next=current with{Revision=rev,Hash=hash,File=Version(current.Id,rev)};
            using var source=ReadLocked(At(current.Source));
            using var old=ReadLocked(At(current.File));
            using var external=Origin!=null && File.Exists(Origin)?ReadLocked(Origin):null;
            void Confirm(){
                Verify();
                if(d!=Document || d.Revision!=rev || d.Chart.Info.Hash!=hash || Current!=current)
                    throw new IOException("修订过期");
            }
            var file=At(next.File);
            Fault("before-chart",file);
            d.Publish(file,Confirm);Fault("after-chart",file);
            using var candidate=ReadLocked(file);
            Commit(manifest.Tracks.Select(x=>x==current?next:x).ToArray(),()=>{
                Confirm();if(Digest(candidate)!=hash)throw new IOException("新版本已失效");
            });
            Current=next;savedChart=d.Chart;d.Mark(hash);
        });
    }
    public Project Fork(string parent,View view){
        var blocked=Tracks.SelectMany(t=>Input(t.Id).ProtectedOrigins).ToArray();
        if(Under(parent,Root) || blocked.Any(path=>Protected(parent,path)))
            throw new IOException("请选择其他独立目录");
        var d=Document;
        // The new project is based on the verified internal snapshot, never the changed external chart.
        var fork=CreateInternal(parent,new(d.Source,d.Original,view,Item.LinkedAudio,false,""),null,blocked);
        try{
            d.Exclusive(()=>{
                var t=fork.Current;var next=t with{Revision=d.Revision,Hash=d.Chart.Info.Hash,File=Version(t.Id,d.Revision)};
                d.Publish(fork.At(next.File),fork.CheckManifest);
                fork.Commit([next],()=>fork.Load(next));
                fork.Finish(false);fork.Attach(t.Id,view);
            });
            return fork;
        }catch{fork.Dispose();throw;}
    }
    public void Remember(View view,string? audio){
        if(PreviousOnly)return;
        var data=Json(new Position(manifest.ProjectId,Current.Id,Document.Chart.Info.Hash,view,audio));
        foreach(string rel in new[]{$".editor/sessions/{Current.Id:N}.json",".editor/sessions/last.json"}){
            string path=At(rel);
            Atomic(path,data,File.Exists(path)?Hash(Read(path)):null);
        }
    }
    void Attach(Guid id,View? initial=null){
        Current=manifest.Tracks.Single(x=>x.Id==id);Document=Load(Current);
        savedChart=Document.Chart;
        Links input=Input(id);Origin=input.Origin;
        if(Origin!=null){
            if(!File.Exists(Origin))Notice+=" 原谱未连接，使用已核验快照。";
            else if(Hash(Read(Origin))!=Current.Original)Notice+=" 外部原谱已变，保存前请重开或另建工程。";
        }
        if(!PreviousOnly){CheckManifest();StartLog();}
        else Document.Mark("");
        Document.Owner=this;
        var view=initial??new View();string? audio=input.Audio;bool restored=false;
        if(File.Exists(At($".editor/sessions/{id:N}.json"))){
            try{
                var pos=Decode<Position>(Read(At($".editor/sessions/{id:N}.json")));
                if(pos.Project==manifest.ProjectId && pos.Track==id && pos.Hash==Document.Chart.Info.Hash){
                    view=pos.View.Bound(Document.Chart);audio=pos.Audio;restored=true;
                }
            }catch{Notice+=" 会话无法读取，已重置视图。";}
        }
        try{
            if(audio==null && Origin!=null)audio=Paths.Audio(Origin,Document.Chart.Audio,null);
            if(!string.IsNullOrEmpty(audio))Local(audio);else audio=null;
        }catch{audio=null;Notice+=" 请重新定位音频。";}
        Item=new(At(Current.Source),Document.Chart,view.Bound(Document.Chart),audio,restored,
            Notice==""?"工程指纹已核验":Notice);
    }
    public void CheckSwitch(Guid id){
        var target=manifest.Tracks.Single(t=>t.Id==id);
        if(!PreviousOnly)CheckManifest();
        Load(target);Input(target.Id);
        string active=At($".editor/sessions/{id:N}.active");
        if(!PreviousOnly && File.Exists(active)){
            // The session may be truncated. StartLog will retain its bytes and report the fallback.
            Read(active);
        }
    }
    public void Close(bool discard=false){
        if(disposed)return;
        Document.Exclusive(()=>{
            if(Document.Dirty && !discard)throw new IOException("仍有未保存修改，请先保存或明确放弃");
            Finish(discard);Dispose();
        });
    }
    public void Dispose(){
        if(disposed)return;disposed=true;
        // An abandoned session deliberately keeps the active pointer for crash recovery.
        log?.Dispose();writer.Dispose();foreach(var h in pins)h.Dispose();pin.Dispose();
    }
}
