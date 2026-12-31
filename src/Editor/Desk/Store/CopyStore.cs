using Microsoft.Win32.SafeHandles;
namespace AStudio;

// An inbox file is a starting point, never a save destination. The selected
// name is not used as a vault, track, receipt or export identifier.
internal sealed partial class DeskStore
{
    internal sealed record Offer(string Name,DeskSeeds.SourcePlan Plan,bool Existing,string? First,
        DeskExports.Transfer? History,Vault.Stamp? Prior){
        internal PathBook.Layer? Layer {get;init;}
        internal string? MargreteSource {get;init;}
        internal int? FixedR8 {get;init;}
        internal ProjectPack813.Info? Project {get;init;}
        internal string? Picked813 {get;init;}
    }
    internal static byte[]? ReadLayer(Offer offer){
        if(offer.Project!=null)return CaptureProject813(offer).Layer;
        // A missing layer is part of the offer, too. A new neighbouring file
        // must not silently turn a bare chart into a different import.
        if(offer.Picked813!=null)return ReadChart91<byte[]?>(offer.Name,offer.Picked813,
            offer.FixedR8!=null,true,(data,layer)=>{
                if(SourceOffer91(offer.Name,data,offer.Existing,offer.First,offer.Prior)!=offer)
                    throw Conflict("预检后所选谱面或配套文件已改变，请重新预检");
                return layer;
            });
        if(offer.Layer==null)return null;
        if(!ChartFile(offer.Name))throw new InvalidDataException("请核对谱面名。");
        if(offer.FixedR8!=null)return ReadInbox(offer.Name,chart=>{
            if(LabFiles.Digest(chart)!=offer.MargreteSource)throw Conflict("预检后原谱已改变，请重新预检。");
            var converted=EditableMargreteR8.ConvertCopy(chart);
            if(converted.Plan!=offer.Plan||PathBook.Inspect(converted.Layer,offer.Plan.Hash)!=offer.Layer)
                throw Conflict("预检后可编辑副本已变化，请重新预检。");
            return converted.Layer;
        });
        return PinnedRead(Inbox,Path.ChangeExtension(offer.Name,".paths.json"),b=>{
            if(PathBook.Inspect(b,offer.Layer.Chart)!=offer.Layer)throw new InvalidDataException("线稿在预检后发生变化。");
            return b;
        },PathBook.Capacity-2048);
    }
    internal bool AllowInbox=>draftId==null;
    internal static string Inbox=>DeskProgram.Child(DeskProgram.Data,"inbox");
    static bool ChartFile(string name)=>NamedFile813(name,".mgxc");
    static bool NamedFile813(string name,string suffix){
        if(string.IsNullOrWhiteSpace(name)||name!=Path.GetFileName(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
           name.TrimEnd(' ','.')!=name||name.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))return false;
        string ext=Path.GetExtension(name);
        return ext.Equals(suffix,StringComparison.OrdinalIgnoreCase);
    }
    internal static string[] Choices(){
        var folder=Inbox;
        return Directory.EnumerateFiles(folder).Select(f=>Path.GetFileName(f)!).Where(n=>ChartFile(n)||IsProject813(n))
            .OrderByDescending(IsProject813).ThenBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    internal string[] Copies(){
        lock(gate){
            Alive();
            if(!AllowInbox)return [];
            LabFiles.GuardFolder(root);
            return Directory.EnumerateFileSystemEntries(root).Select(f=>Path.GetFileName(f)!)
                .Select(name=>name.StartsWith("track-",StringComparison.Ordinal)?name[6..]:
                    name.StartsWith("opened-",StringComparison.Ordinal)&&name.EndsWith(".json",StringComparison.Ordinal)?name[7..^5]:"")
                .Where(DeskSeeds.IsCopy).Where(Supported).Distinct(StringComparer.Ordinal)
                .Where(id=>Directory.Exists(Path.Combine(root,"track-"+id))&&File.Exists(Path.Combine(root,"opened-"+id+".json")))
                .Order(StringComparer.Ordinal).ToArray();
        }
    }
    static byte[] ReadBytes91(FileStream f,int limit){
        if(f.Length<1||f.Length>limit)throw new IOException("文件为空或超过容量上限。");
        var b=new byte[checked((int)f.Length)];
        f.ReadExactly(b);
        return b;
    }
    static T PinnedRead<T>(string folder,string name,Func<byte[],T> accept,int limit=VaultFiles.Limit){
        var pins=new List<SafeFileHandle>();
        try{
            string path=Path.Combine(DeskExports.PinDirectory(folder,pins),name);
            LabFiles.GuardFile(path);
            if((File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
                throw new InvalidDataException("请使用普通本地文件副本");
            using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            LabFiles.CheckHandle(f);
            var b=ReadBytes91(f,limit);
            LabFiles.CheckHandle(f);
            return accept(b);
        }finally{for(int i=pins.Count-1;i>=0;i--)pins[i].Dispose();}
    }
    static T ReadInbox<T>(string name,Func<byte[],T> accept){
        if(!ChartFile(name))throw new InvalidDataException("请选择收件夹内的 .mgxc 文件");
        string folder=Inbox;
        if(!Directory.EnumerateFiles(folder).Any(p=>Path.GetFileName(p)==name))
            throw new IOException("收件夹里的副本已变动，请刷新后重试");
        return PinnedRead(folder,name,accept);
    }
    static string FirstCommit(Vault vault,string folder,string origin){
        var stamp=vault.VerifyArchive();
        if(vault.RecoveryOnly||stamp.Generation!=1||stamp.Revision!=0||stamp.Chart!=origin||
            stamp.First!=stamp.Marker||vault.Doc.View.Dirty||vault.Doc.History().Length!=0||
            Directory.EnumerateFileSystemEntries(folder).Count()!=5)
            throw Conflict("仅能补全唯一且完整的 r0 登记，有其他历史或残留文件，已保留现场");
        return stamp.First;
    }
    (bool Exists,string? First) InspectSlot(DeskSeeds.SourcePlan plan){
        string id=plan.Id,folder=Path.Combine(root,"track-"+id),receipt=Path.Combine(root,"opened-"+id+".json");
        bool slot=Directory.Exists(folder),seen=File.Exists(receipt);
        if(slot==seen&&Path.Exists(folder)==slot&&Path.Exists(receipt)==seen)return (slot,null);
        if(!slot||Path.Exists(receipt)||!DeskSeeds.IsCopy(id)||opened.ContainsKey(id))
            throw Conflict("同一副本已有不完整的登记，保留现场");
        LabFiles.GuardFolder(folder);
        if(plan.Objects==0)RequireBlankFirst(id);
        LoadCopy(folder,id);
        using var check=Vault.Open(root,id,DeskSeeds.Open(id));
        return (false,FirstCommit(check,folder,plan.Hash));
    }
    static void LoadCopy(string folder,string id){
        PinnedRead(folder,"origin.mgxc",bytes=>{
            var plan=DeskSeeds.ExamineOrigin(bytes);
            if(id!=plan.Id)throw Conflict("起始副本与登记编号不同");
            DeskSeeds.Install(plan,bytes);
            return true;
        });
    }
}
