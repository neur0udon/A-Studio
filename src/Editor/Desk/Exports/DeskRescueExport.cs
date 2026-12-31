using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AStudio;

// Keep the ordinary export's guards and exact V1 encoding in one place.
internal static partial class DeskExports
{
    internal static void PinRescueDirectory(string path,List<SafeFileHandle> pins) =>
        PinDirectory(path,pins);

    // DeskExports.Save already checked the chart, parsed it and replayed the
    // journal. Bind all published files back to this exact in-memory frame
    // and keep them read-locked until the whole batch has been checked.
    internal static void PinRescuePair(string chart,Document doc,Frame frame,List<FileStream> files,byte[]? layer){
        if(layer!=null){
            var extra=Open(Path.ChangeExtension(chart,".paths.json"));
            files.Add(extra);
            Require(extra.Length==layer.Length&&Read(extra).AsSpan().SequenceEqual(layer),"应急副本的线稿与内存不符");
        }
        if(HoldOrigin(chart,doc,frame.Ledger.Track,false) is {} origin)files.Add(origin);
        var data=Open(chart);
        files.Add(data);
        var log=Open(Path.ChangeExtension(chart,".journal.json"));
        files.Add(log);
        var k=frame.Key;
        Require(data.Length is >0 and <=Limit&&log.Length is >0 and <=Limit&&
            log.Length==frame.Ledger.ExportBytes(frame.Dirty)&&
            Convert.ToHexStringLower(SHA256.HashData(data))==k.Hash,"应急副本的谱面或日志长度不符");
        bool binary=frame.Layout=="B";
        int rows=frame.ShortRows;
        var expected=Encode(new Receipt(1,Path.GetFileName(chart),frame.Layout,
            !binary&&rows==0?"V2":frame.Layout,binary?"MGXC/4":"MGCF0/V2",
            binary||rows==0?null:frame.Layout=="T"?11:10,rows,doc.SourceHash,k.Hash,
            checked((int)data.Length),k.Document,k.Revision,frame.Dirty,frame.UndoCount,frame.RedoCount,
            doc.History(),"LOCKED",0));
        Require(expected.Length==log.Length&&SHA256.HashData(log).AsSpan().SequenceEqual(SHA256.HashData(expected)),
            "应急副本的历史与内存文档不符");
    }
}

internal static class DeskRescueExport
{
    sealed record Item(string Track,Document Doc,Frame Frame);
    static void Require(bool ok,string message){
        if(!ok)throw new ChartEditException("EXPORT",message);
    }
    static void CheckRoot(string exports){
        Require(OperatingSystem.IsWindows()&&Environment.Is64BitProcess&&
            exports==Path.Combine(LabFiles.RunRoot,"data","exports")&&
            Path.IsPathFullyQualified(exports)&&Path.GetFullPath(exports)==exports,
            "应急副本仅可写到当前实验工作台的 data/exports");
        LabFiles.GuardFolder(exports);
    }
    static Item[] Prepare(IReadOnlyList<(string Track,Document Doc)> opened){
        ArgumentNullException.ThrowIfNull(opened);
        int count=opened.Count;
        Require(count>=1,"请选择已打开的实验谱面");
        var names=new HashSet<string>(StringComparer.Ordinal);
        var ids=new HashSet<Guid>();
        var items=new Item[count];
        for(int i=0;i<count;i++){
            var (track,doc)=opened[i];
            if(string.IsNullOrEmpty(track)||doc==null||
                !(track is "B" or "T" or "G"||DeskSeeds.IsSample(track))||!names.Add(track))
                throw new ChartEditException("EXPORT","应急副本含未知、缺失或重复的实验谱面");
            var f=doc.View;
            Require(DeskSeeds.Resolve(f.Layout,doc.SourceHash)==track&&f.Ledger.Track==track&&
                f.Key.Document!=Guid.Empty&&ids.Add(f.Key.Document),track+" 的来源或文档身份不符");
            Require(f.Ledger.CanExport(f.Dirty)&&f.Ledger.ExportBytes(f.Dirty)>0&&
                f.Ledger.Compact<=LedgerSize.Limit,track+" 的谱面或历史超过单文件 64 MiB 上限");
            items[i]=new(track,doc,f);
        }
        // The store supplies a snapshot under its gate. Keep the same order
        // for the short final document locks even if a caller reordered it.
        return items.OrderBy(item=>item.Track,StringComparer.Ordinal).ToArray();
    }
    static void Unchanged(Item item){
        if(!ReferenceEquals(item.Doc.View,item.Frame))
            throw new ChartEditException("STALE",item.Track+" 在应急导出期间已变化，请重试");
    }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateDirectoryW(string path,IntPtr security);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,
        uint creation,uint flags,IntPtr template);
    [StructLayout(LayoutKind.Explicit,Size=52)]
    struct DirectoryInfoByHandle {
        [FieldOffset(0)] public FileAttributes Attributes;
        [FieldOffset(28)] public uint Volume;
        [FieldOffset(44)] public uint High;
        [FieldOffset(48)] public uint Low;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file,out DirectoryInfoByHandle info);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle file,int kind,byte[] data,uint length);

    static (uint Volume,uint High,uint Low) Identity(SafeFileHandle handle){
        if(handle.IsInvalid||!GetFileInformationByHandle(handle,out var info)||
            (info.Attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)
            throw new IOException("无法核实本次应急副本的目录身份");
        return(info.Volume,info.High,info.Low);
    }
    static void ValidateContents(string stage,HashSet<string> paths){
        LabFiles.GuardFolder(stage);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(string path in Directory.EnumerateFileSystemEntries(stage))
            Require(paths.Contains(path)&&seen.Add(path)&&
                (File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0,
                "应急副本中出现了其他文件或目录");
        Require(seen.SetEquals(paths),"应急副本缺少谱面或配套日志");
    }

    // Rename the identity we created, not whatever happens to occupy its name
    // after the export pins are released. No replace flag, no copy fallback.
    static void Publish(string exports,string stage,string destination,string id,
        (uint Volume,uint High,uint Low) created,HashSet<string> paths){
        CheckRoot(exports);
        Require(stage==Path.Combine(exports,"incomplete-"+id)&&destination==Path.Combine(exports,"rescue-"+id)&&
            Path.GetDirectoryName(stage)==exports&&Path.GetDirectoryName(destination)==exports&&
            !Path.Exists(destination),"应急副本目录不符或目标已存在");
        LabFiles.GuardFolder(stage);
        // DELETE access is required by the Windows rename operation. Open the
        // directory itself and refuse to follow a substituted reparse point.
        const uint RenameAccess=0x10000|0x80, DirectoryFlags=0x02000000|0x00200000;
        using var source=CreateFileW(@"\\?\"+stage,RenameAccess,3,IntPtr.Zero,3,DirectoryFlags,IntPtr.Zero);
        Require(Identity(source)==created,"应急副本目录已被替换，保留现状");
        ValidateContents(stage,paths);
        // FILE_RENAME_INFO on the x64-only lab host. A zeroed header keeps
        // ReplaceIfExists false and RootDirectory null for the absolute path.
        const int FileRenameInfo=3, NameOffset=20;
        string name=@"\\?\"+destination;
        int bytes=Encoding.Unicode.GetByteCount(name);
        byte[] request=new byte[checked(NameOffset+bytes+2)];
        BinaryPrimitives.WriteInt32LittleEndian(request.AsSpan(16),bytes);
        Encoding.Unicode.GetBytes(name,request.AsSpan(NameOffset));
        Require(!Path.Exists(destination),"应急副本目标已存在，未覆盖");
        if(!SetFileInformationByHandle(source,FileRenameInfo,request,(uint)request.Length))
            throw new IOException($"无法发布整组应急副本（Windows {Marshal.GetLastWin32Error()}）");
    }

    internal sealed record Result(string Directory,int Count,int Layers,string[] Incomplete);
    internal static Result Save(string exports,IReadOnlyList<(string Track,Document Doc)> opened,PathBook? active){
        int layers=0;
        var incomplete=new List<string>();
        CheckRoot(exports);
        var items=Prepare(opened);
        string id=Guid.NewGuid().ToString("N");
        string stage=Path.Combine(exports,"incomplete-"+id);
        string destination=Path.Combine(exports,"rescue-"+id);
        var pins=new List<SafeFileHandle>();
        var files=new List<FileStream>(2*items.Length);
        var paths=new HashSet<string>(StringComparer.Ordinal);
        try{
            DeskExports.PinRescueDirectory(exports,pins);
            if(Path.Exists(destination)||!CreateDirectoryW(@"\\?\"+stage,IntPtr.Zero))
                throw new IOException("无法新建独立应急副本目录，未使用已有目录");
            DeskExports.PinRescueDirectory(stage,pins);
            var created=Identity(pins[^1]);
            ValidateContents(stage,paths);
            foreach(var item in items){
                Unchanged(item);
                byte[]? layer;
                try{
                    layer=PathBook.RescueLayer813(item.Track,item.Doc,item.Frame,active);
                }catch(Exception e)when(e is not OutOfMemoryException){
                    // A damaged sidecar must not prevent rescue of the base and journal.
                    // Disclose which tracks need their original line history kept.
                    incomplete.Add(item.Track);
                    layer=null;
                }
                Unchanged(item);
                string chart=DeskExports.Save(item.Doc,stage,layer);
                Unchanged(item);
                Require(Path.GetDirectoryName(chart)==stage&&Path.GetExtension(chart)==".mgxc"&&
                    Path.GetFileName(chart).StartsWith($"desk-{item.Track}-r{item.Frame.Key.Revision:D6}-",StringComparison.Ordinal)&&
                    paths.Add(chart)&&paths.Add(Path.ChangeExtension(chart,".journal.json")),
                    item.Track+" 的导出文件名或配对异常");
                if(DeskSeeds.IsCopy(item.Track))
                    Require(paths.Add(DeskExports.OriginPath(chart)),"重复的应急起点");
                if(layer!=null){
                    Require(paths.Add(Path.ChangeExtension(chart,".paths.json")),"应急副本的线稿重复");
                    layers++;
                }
                DeskExports.PinRescuePair(chart,item.Doc,item.Frame,files,layer);
            }
            Require(paths.Count==layers+items.Length*2+items.Count(i=>DeskSeeds.IsCopy(i.Track))&&files.Count==paths.Count,"应急副本数量不符");
            ValidateContents(stage,paths);
            foreach(var file in files)LabFiles.CheckHandle(file);

            void Finish(int index){
                if(index<items.Length){
                    var item=items[index];
                    item.Doc.Exclusive(()=>{Unchanged(item);Finish(index+1);});
                    return;
                }
                // Windows directory rename requires all child handles closed.
                // Keep both sets of ancestor pins until after publication.
                foreach(var file in files)file.Dispose();
                files.Clear();
                pins[^1].Dispose();
                Publish(exports,stage,destination,id,created,paths);
            }
            Finish(0);
            return new(destination,items.Length,layers,[..incomplete]);
        }finally{
            foreach(var file in files)file.Dispose();
            for(int i=pins.Count-1;i>=0;i--)pins[i].Dispose();
        }
    }
}
