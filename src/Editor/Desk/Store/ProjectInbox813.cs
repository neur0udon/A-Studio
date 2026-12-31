using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
namespace AStudio;

internal sealed partial class DeskStore
{
    internal static bool IsProject813(string name)=>NamedFile813(name,".astudio");

    // Only a local chooser can supply this path. The optional write-back
    // binding lives in memory and never comes from the package or a recent list.
    internal Offer PreviewPicked813(string path){
        if(!IsProject813(Path.GetFileName(path)))throw new InvalidDataException("请选择 .astudio 工程文件。");
        return PreviewPath91(path,false);
    }
    internal Offer PreviewPath91(string path,bool editable){
        if(!AllowInbox)throw new InvalidDataException("命名草稿请使用原有的迁入入口。");
        var name=Path.GetFileName(path);
        return ReadSet(name,data=>DescribeCopy(name,data),editable,picked:path);
    }

    // LabFiles.CheckHandle intentionally applies only inside the workbench.
    // For the local chooser, open from a pinned parent without following
    // links. Only ERROR_FILE_NOT_FOUND counts as an absent sidecar.
    [StructLayout(LayoutKind.Explicit,Size=52)]
    struct PickedInfo91 {
        [FieldOffset(0)] public FileAttributes Attributes;
        [FieldOffset(40)] public uint Links;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,FileShare share,IntPtr security,
        FileMode creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",ExactSpelling=true,SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle,out PickedInfo91 info);
    static SafeFileHandle? OpenPicked91(string path,List<SafeFileHandle> pins,bool directory=false,bool optional=false,bool replacing=false){
        const uint noFollow=0x00200000,backup=0x02000000,attributes=0x80,read=0x80000000;
        var handle=CreateFileW(@"\\?\"+path,directory?attributes:read,directory?FileShare.ReadWrite:
            replacing?FileShare.Read|FileShare.Delete:FileShare.Read,
            IntPtr.Zero,FileMode.Open,directory?noFollow|backup:noFollow,IntPtr.Zero);
        if(handle.IsInvalid){
            int error=Marshal.GetLastWin32Error();
            handle.Dispose();
            if(optional&&error==2)return null;
            throw new IOException($"无法读取本地文件或目录 {Path.GetFileName(path)}（Windows {error}）。");
        }
        pins.Add(handle);
        if(!GetFileInformationByHandle(handle,out var info)||
           (info.Attributes&(FileAttributes.Offline|FileAttributes.Device|FileAttributes.ReparsePoint))!=0||
           info.Attributes.HasFlag(FileAttributes.Directory)!=directory||(!directory&&info.Links!=1))
            throw new InvalidDataException("请选择本地磁盘上的普通文件，谱面和配套文件均不能是链接。");
        var actual=LocalPath.Physical(handle);
        if(!string.Equals(actual,path,StringComparison.OrdinalIgnoreCase)||
            !directory&&Path.GetFileName(actual)!=Path.GetFileName(path))
            throw new InvalidDataException("所选文件位置或名称已改变，请重新选择。");
        return handle;
    }
    static string PinPickedFolder91(string path,string name,List<SafeFileHandle> pins){
        if(path.Length<4||!char.IsAsciiLetter(path[0])||path[1]!=':'||path[2]!='\\'||
           path.AsSpan(2).Contains(':')||Path.GetFullPath(path)!=path||Path.GetFileName(path)!=name||
           new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram))
            throw new InvalidDataException("请在本地磁盘上选择谱面或工程。");
        string folder=path[..3];
        OpenPicked91(folder,pins,directory:true);
        foreach(string part in path[3..].Split('\\').SkipLast(1)){
            if(part.Length==0||part.TrimEnd(' ','.')!=part)
                throw new InvalidDataException("请使用普通本地目录中的文件。");
            folder=Path.Combine(folder,part);
            OpenPicked91(folder,pins,directory:true);
        }
        return folder;
    }
    static T ReadPickedChart91<T>(string path,string name,string layerName,string log,string origin,
        Func<byte[],byte[]?,byte[]?,byte[]?,T> inspect){
        var pins=new List<SafeFileHandle>();
        try{
            string folder=PinPickedFolder91(path,name,pins);
            FileStream? Side(string side){
                var handle=OpenPicked91(Path.Combine(folder,side),pins,optional:true);
                return handle==null?null:new FileStream(handle,FileAccess.Read);
            }
            using var chart=new FileStream(OpenPicked91(path,pins)!,FileAccess.Read);
            using var layer=Side(layerName);
            using var history=Side(log);
            using var seed=Side(origin);
            return inspect(ReadBytes91(chart,VaultFiles.Limit),
                layer==null?null:ReadBytes91(layer,PathBook.Capacity-2048),
                history==null?null:ReadBytes91(history,VaultFiles.Limit),
                seed==null?null:ReadBytes91(seed,VaultFiles.Limit));
        }finally{for(int i=pins.Count-1;i>=0;i--)pins[i].Dispose();}
    }
    static ProjectPack813.Contents OpenProject813(string name,string? picked)=>
        WithProject91(name,picked,ProjectPack813.Read);
    static T WithProject91<T>(string name,string? picked,Func<FileStream,T> consume){
        if(!IsProject813(name))throw new InvalidDataException("请选择 .astudio 工程文件。");
        var pins=new List<SafeFileHandle>();
        try{
            if(picked!=null){
                PinPickedFolder91(picked,name,pins);
                using var local=new FileStream(OpenPicked91(picked,pins)!,FileAccess.Read,65536);
                return consume(local);
            }
            string path=Path.Combine(DeskExports.PinDirectory(Inbox,pins),name);
            LabFiles.GuardFile(path);
            if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Offline|
                FileAttributes.Directory|FileAttributes.Device))!=0)
                throw new InvalidDataException("请使用普通本地工程文件。");
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536);
            LabFiles.CheckHandle(stream);
            return consume(stream);
        }finally{for(int i=pins.Count-1;i>=0;i--)pins[i].Dispose();}
    }
    static DeskExports.Incoming InspectProject813(ProjectPack813.Contents p,string? picked){
        if(!MargreteBinary.IsBinary(p.Chart))throw new InvalidDataException("工程内的谱面格式不受支持。");
        var incoming=DeskExports.Rebuild(p.ChartName,p.Chart,p.Journal,p.Origin);
        if(p.Layer==null&&MargreteBinary.TagsR8(p.Chart).Editable)
            throw new InvalidDataException("工程缺少可编辑线稿。");
        var layer=p.Layer==null?null:PathBook.InspectProject(p.Layer,incoming.Plan,incoming.Rebuilt!.View);
        return incoming with{Layer=layer,Project=p.Meta,Picked813=picked};
    }
    internal static ProjectPack813.Contents CaptureProject813(Offer offer){
        var pack=OpenProject813(offer.Name,offer.Picked813);
        if(pack.Meta!=offer.Project||pack.Meta.PackageHash!=offer.Project?.PackageHash)
            throw Conflict("预检后工程已改变，请重新预检。");
        return pack;
    }
}
