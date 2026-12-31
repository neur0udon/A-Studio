using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
namespace AStudio;

// The catalog can be lost without affecting a chart. No filename or directory
// in its data is interpreted as a path. The binding is specific to one vault.
internal sealed partial class DeskStore
{
    internal sealed record LibraryId(string Id,string Source,string First);
    internal sealed record Position(int Revision,string Marker,string Chart,double Origin,double Range);
    internal sealed record Sheet(string Id,LibraryId? Binding,string Name,long Serial,long Access,Position? Last,string Warning);
    sealed record Registration(int Schema,string Layout,string Source,string First);
    sealed record Metadata(int Schema,long Serial,LibraryId Binding,string Name,long Access,Position? Last);
    sealed record Packet(Metadata Data,string SHA256);
    sealed record IndexFile(string File,long Serial);
    sealed record LibraryIndex(long Serial,Dictionary<string,IndexFile> Latest,string Warning);
    static readonly string Corrupt="名称或位置记录无法核实，已使用来源编号。";
    const long MaxSerial=999_999_999_999L;
    const int MetaCap=8192;
    string LibraryFolder=>Path.Combine(Path.GetDirectoryName(root)!,"library");
    void ForLibrary(){
        Alive();
        if(!AllowInbox||!root.Equals(Path.Combine(DeskProgram.Data,"store"),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("此工作台使用独立的草稿入口");
        VerifyBytes(lease,header);
    }
    static string FileFor(long serial,string id)=>$"sheet-{serial:D12}-{id}.json";
    static bool Hex(string? hash)=>hash is {Length:64}&&hash.AsSpan().IndexOfAnyExcept("0123456789abcdef")<0;
    static bool ViewBounds(double origin,double range)=>double.IsFinite(origin)&&double.IsFinite(range)&&
        range>=1&&origin>=0&&origin+range<=DeskMotion.Limit;
    internal static bool GoodName(string? name){
        if(string.IsNullOrWhiteSpace(name)||name.Length>120||name.Trim()!=name)return false;
        // Reject broken UTF-16, hidden formatting controls and line breaks.
        int count=0;
        for(int i=0;i<name.Length;i++){
            if(++count>60)return false;
            var kind=CharUnicodeInfo.GetUnicodeCategory(name,i);
            if(kind is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate)return false;
            if(char.IsHighSurrogate(name[i]))i++;
        }
        return true;
    }
    internal static string Unnamed(string id)=>id[0]+" 稿 · "+id[2..12];
    internal static string Suggested(Offer offer){
        if(offer.Project is {} p&&GoodName(p.Title))return p.Title;
        string name=Path.GetFileNameWithoutExtension(offer.Name).Trim();
        if(offer.History!=null)return "迁入稿 · "+offer.Plan.Id[2..12];
        if(GoodName(name))return name;
        var chars=name.EnumerateRunes().ToArray();
        if(chars.Length>60){
            string shortened=string.Concat(chars.Take(36))+"…"+string.Concat(chars.TakeLast(20));
            if(GoodName(shortened))return shortened;
        }
        return Unnamed(offer.Plan.Id);
    }
    static bool Optional(Exception e)=>e is IOException or UnauthorizedAccessException or InvalidDataException or
        ArgumentException or JsonException or NotSupportedException or ChartEditException or OverflowException;
    LibraryIndex ScanIndex(){
        var rows=new Dictionary<string,IndexFile>(StringComparer.Ordinal);
        string folder=LibraryFolder;
        if(!Path.Exists(folder))return new(0,rows,"");
        LabFiles.GuardFolder(folder);
        long latest=0;string warning="";
        foreach(string path in Directory.EnumerateFileSystemEntries(folder)){
            var n=Path.GetFileName(path);
            if(!n.StartsWith("sheet-",StringComparison.OrdinalIgnoreCase))continue;
            if(n.Length!=46||!long.TryParse(n.AsSpan(6,12),NumberStyles.None,CultureInfo.InvariantCulture,out var seq)||
                seq<1||!DeskSeeds.IsCopy(n[19..41])||FileFor(seq,n[19..41])!=n){
                warning="部分显示记录的文件名异常，已忽略。";continue;
            }
            string id=n[19..41];latest=Math.Max(latest,seq);
            if(!rows.TryGetValue(id,out var old)||seq>old.Serial)rows[id]=new(n,seq);
        }
        return new(latest,rows,warning);
    }
    LibraryId IdentityFor(string id){
        CheckFormat(id);
        if(!DeskSeeds.IsCopy(id))throw Conflict("不属于自定义稿");
        string folder=Path.Combine(root,"track-"+id);
        string receipt="opened-"+id+".json";
        if(!Directory.Exists(folder))throw Conflict("缺少历史目录，请从完整备份恢复");
        if(!File.Exists(Path.Combine(root,receipt)))throw Conflict("缺少起稿登记。空白首代请在此核对，其他完整 r0 从「起稿」预检");
        LabFiles.GuardFolder(folder);
        var data=PinnedRead(root,receipt,bytes=>{
            var r=JsonSerializer.Deserialize<Registration>(bytes);
            if(r==null||r.Schema!=1||r.Layout!=id||!Hex(r.Source)||!Hex(r.First)||r.Source[..20]!=id[2..]||
               !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(r,LabFiles.Json)))
                throw Conflict("副本登记异常，请核对存档");
            return r;
        },2048);
        string origin=Path.Combine(folder,"origin.mgxc");
        LabFiles.GuardFile(origin);
        if(!File.Exists(origin))throw Conflict("找不到起始副本，请保留原工作台");
        if(PinnedRead(folder,"commit-00000001.json",LabFiles.Digest,4096)!=data.First)
            throw Conflict("首代与登记信息不同");
        return new(id,data.Source,data.First);
    }
    static byte[] LibraryBytes(Metadata data)=>JsonSerializer.SerializeToUtf8Bytes(
        new Packet(data,LabFiles.Digest(JsonSerializer.SerializeToUtf8Bytes(data))));
    static Metadata ParseRecord(byte[] bytes,LibraryId binding,long seq){
        var v=JsonSerializer.Deserialize<Packet>(bytes)?.Data;
        if(v==null||v.Schema!=1||v.Serial!=seq||v.Binding!=binding||!GoodName(v.Name)||
            v.Access<0||v.Access>seq||(v.Last==null)!=(v.Access==0)||
            v.Last is {} pos&&(pos.Revision<0||!Hex(pos.Chart)||!Hex(pos.Marker)||!ViewBounds(pos.Origin,pos.Range))||
            !bytes.AsSpan().SequenceEqual(LibraryBytes(v)))throw new InvalidDataException(Corrupt);
        return v;
    }
    Sheet GetSheet(LibraryIndex index,string id){
        LibraryId binding;
        try{binding=IdentityFor(id);}
        catch(Exception ex)when(Optional(ex)){
            string detail=ex is ChartEditException?ex.Message:"起点或登记不完整，请保留现场并核对备份。";
            return new(id,null,Unnamed(id),0,0,null,detail);
        }
        if(!index.Latest.TryGetValue(id,out var next))return new(id,binding,Unnamed(id),0,0,null,index.Warning);
        try{
            var v=PinnedRead(LibraryFolder,next.File,b=>ParseRecord(b,binding,next.Serial),MetaCap);
            return new(id,binding,v.Name,v.Serial,v.Access,v.Last,index.Warning);
        }catch(Exception e)when(Optional(e)){
            return new(id,binding,Unnamed(id),next.Serial,0,null,Corrupt);
        }
    }
    internal Sheet[] Catalog(){
        lock(gate){
            Alive();
            if(!AllowInbox)return [];
            ForLibrary();
            LibraryIndex index;
            try{index=ScanIndex();}
            catch(Exception e)when(Optional(e)){index=new(0,new(),Corrupt);}
            return Directory.EnumerateFileSystemEntries(root).Select(f=>Path.GetFileName(f)!)
                .Select(n=>n.StartsWith("track-",StringComparison.Ordinal)?n[6..]:
                    n.StartsWith("opened-",StringComparison.Ordinal)&&n.EndsWith(".json",StringComparison.Ordinal)?n[7..^5]:"")
                .Where(DeskSeeds.IsCopy).Concat(index.Latest.Keys).Distinct(StringComparer.Ordinal)
                .Where(Supported)
                .Select(id=>GetSheet(index,id)).OrderByDescending(x=>x.Binding!=null)
                .ThenByDescending(x=>x.Access).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        }
    }
    static void Match(Vault.Stamp stamp,Document doc,LibraryId identity){
        if(stamp.First!=identity.First||doc.SourceHash!=identity.Source)
            throw Conflict("谱面与选中的来源或首代不一致，请刷新列表");
    }
    // Recheck the selected identity and the full ledger on activation. The
    // preliminary list deliberately avoids replaying all histories on startup.
    internal Position? Resume(Sheet choice){
        lock(gate){
            ForLibrary();
            if(choice.Binding is not {} identity||IdentityFor(choice.Id)!=identity)
                throw Conflict("选择后登记信息已变化，请刷新列表");
            LibraryIndex index;
            try{index=ScanIndex();}catch(Exception e)when(Optional(e)){index=new(0,new(),Corrupt);}
            var fresh=GetSheet(index,choice.Id);
            if(fresh!=choice)throw Conflict("选择后名称或位置发生变化，请刷新列表");
            var doc=OpenCore(choice.Id,null,null,identity);
            var slot=opened[choice.Id];
            VerifyBytes(slot.Receipt,slot.Identity);
            var stamp=slot.Vault.VerifyArchive();
            Match(stamp,doc,identity);
            var frame=doc.View;
            return choice.Last is {} mark&&stamp.Marker==mark.Marker&&stamp.Revision==mark.Revision&&
                stamp.Chart==mark.Chart&&!frame.Dirty&&frame.Key.Revision==stamp.Revision&&frame.Key.Hash==stamp.Chart?mark:null;
        }
    }
    void ValidateNameTarget(LibraryId identity){
        string id=identity.Id;
        if(opened.TryGetValue(id,out var slot)){
            VerifyBytes(slot.Receipt,slot.Identity);
            Match(slot.Vault.VerifyArchive(),slot.Vault.Doc,identity);
        }else{
            LoadCopy(Path.Combine(root,"track-"+id),id);
            using var check=Vault.Open(root,id,DeskSeeds.Open(id));
            if(check.RecoveryOnly)throw Conflict("历史异常，暂不能改名");
            Match(check.VerifyArchive(),check.Doc,identity);
        }
    }
    internal Sheet NameSheet(Sheet choice,string name){
        lock(gate){
            ForLibrary();
            if(!GoodName(name))throw new ArgumentException("请输入 1 至 60 个可显示字符，不含换行或首尾空格。");
            if(choice.Binding is not {} identity)throw Conflict("无法核对登记，已保留旧名称");
            var index=ScanIndex();
            if(GetSheet(index,choice.Id)!=choice)throw Conflict("名称或登记已变化，请刷新后重试");
            ValidateNameTarget(identity);
            return name==choice.Name?choice:PublishSheet(index,choice,name,false,choice.Last);
        }
    }
    internal Sheet Remember(string id,double origin,double range,string? suggestion=null){
        lock(gate){
            ForLibrary();
            if(!DeskSeeds.IsCopy(id)||!opened.TryGetValue(id,out var active)||!ViewBounds(origin,range))
                throw Conflict("无效的续写位置");
            VerifyBytes(active.Receipt,active.Identity);
            var doc=active.Vault.Doc;
            var stamp=active.Vault.VerifyArchive();
            var frame=doc.View;
            if(frame.Dirty||frame.Key.Revision!=stamp.Revision||frame.Key.Hash!=stamp.Chart)
                throw Conflict("仅保存已同步谱面的视野");
            var index=ScanIndex();var choice=GetSheet(index,id);
            if(choice.Binding is not {} identity)throw Conflict("无法验证来源");
            // A locked, stale or corrupt sheet must not be covered by an automatic fallback name.
            if(choice.Serial>0&&choice.Warning==Corrupt)throw new IOException("名称暂时无法核实，保留先前记录");
            Match(stamp,doc,identity);
            string name=choice.Serial==0&&GoodName(suggestion)?suggestion!:choice.Name;
            var last=new Position(stamp.Revision,stamp.Marker,stamp.Chart,origin,range);
            if(choice.Serial==index.Serial&&choice.Access==choice.Serial&&choice.Name==name&&choice.Last==last)return choice;
            return PublishSheet(index,choice,name,true,last);
        }
    }
    Sheet PublishSheet(LibraryIndex prior,Sheet sheet,string name,bool visit,Position? last){
        if(prior.Serial>=MaxSerial||sheet.Binding==null)throw Conflict("显示记录已达到上限");
        long seq=prior.Serial+1;
        var item=new Metadata(1,seq,sheet.Binding,name,visit?seq:sheet.Access,last);
        var bytes=LibraryBytes(item);
        _=ParseRecord(bytes,sheet.Binding,seq);
        var handles=new List<SafeFileHandle>();
        try{
            var folder=DeskProgram.Child(Path.GetDirectoryName(root)!,"library");
            DeskExports.PinDirectory(folder,handles);
            var checkedIndex=ScanIndex();
            if(checkedIndex.Serial!=prior.Serial||GetSheet(checkedIndex,sheet.Id)!=sheet)
                throw Conflict("显示记录已更新，请刷新列表");
            string file=FileFor(seq,sheet.Id);
            string path=Path.Combine(folder,file);
            LabFiles.GuardFile(path);
            using(var s=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1)){
                LabFiles.CheckHandle(s);
                s.Write(bytes);s.Flush(true);VerifyBytes(s,bytes);
            }
            var ready=GetSheet(ScanIndex(),sheet.Id);
            if(ready.Serial!=seq||ready.Binding!=item.Binding||ready.Access!=item.Access||
               ready.Name!=name||ready.Last!=last)throw new IOException("无法回读显示记录");
            return ready;
        }finally{for(int i=handles.Count-1;i>=0;i--)handles[i].Dispose();}
    }
}
