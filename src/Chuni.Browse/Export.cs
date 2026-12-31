using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Security.Cryptography;
using System.Text;
namespace M11;

public sealed partial class WorkDocument
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle,StringBuilder path,uint capacity,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateDirectoryW(string name,IntPtr security);
    static string Actual(SafeFileHandle file)
    {
        var buf=new StringBuilder(32768);
        uint length=GetFinalPathNameByHandleW(file,buf,(uint)buf.Capacity,0);
        if(length<7 || length>=buf.Capacity || !buf.ToString().StartsWith(@"\\?\") || buf[5]!=':')
            throw new IOException("无法确认本地目录身份");
        var path=buf.ToString()[4..];Paths.Check(path);return path;
    }
    static SafeFileHandle Pin(string folder)=>CreateFileW(folder,0,3,IntPtr.Zero,3,0x02000000,IntPtr.Zero);
    internal static bool Under(string path,string root){
        var prefix=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var value=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return value.Equals(prefix,StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith(Path.EndsInDirectorySeparator(prefix)?prefix:prefix+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    }
    internal static bool Protected(string folder,string source){
        if(Under(folder,Path.GetDirectoryName(source)!) || Under(folder,AppContext.BaseDirectory))return true;
        var app=new DirectoryInfo(AppContext.BaseDirectory);
        if(app.Parent is {} package && File.Exists(Path.Combine(package.FullName,"SHA256SUMS.txt")) &&
           File.Exists(Path.Combine(package.FullName,"Run.cmd")) && Under(folder,package.FullName))return true;
        // Recognise actual project roots, even from a portable package. A leaf
        // name such as "reports" has no special meaning by itself.
        for(DirectoryInfo? dir=new(folder);dir!=null;dir=dir.Parent){
            if(File.Exists(Path.Combine(dir.FullName,"Chuni.slnx")) &&
                Directory.Exists(Path.Combine(dir.FullName,"src","Chuni.Core")))return true;
            if(Directory.Exists(Path.Combine(dir.FullName,"Margrete_2.4.0")) &&
                Directory.Exists(Path.Combine(dir.FullName,"Tools")))return true;
        }
        return false;
    }
    readonly object commit=new();

    [StructLayout(LayoutKind.Explicit,Size=52)]
    struct WinInfo{[FieldOffset(40)]public uint Links;}
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file,out WinInfo info);
    [StructLayout(LayoutKind.Explicit,Size=256)]
    struct LinuxInfo{[FieldOffset(16)]public uint Links;}
    [DllImport("libc",EntryPoint="statx",SetLastError=true)]
    static extern int Statx(int fd,string path,int flags,int mask,out LinuxInfo info);
    [DllImport("libc",EntryPoint="mkdir",SetLastError=true)]
    static extern int Mkdir(string path,uint mode);
    internal static void Local(string name){
        if(!Path.IsPathFullyQualified(name) ||
           OperatingSystem.IsWindows() && (name.StartsWith('\\') || name[2..].Contains(':') ||
             new DriveInfo(Path.GetPathRoot(name)!).DriveType!=DriveType.Fixed))
            throw new IOException("请选择本机固定磁盘上的独立目录");
        Paths.Check(name);
    }
    internal static void VerifyIdentity(FileStream file){
        var h=file.SafeFileHandle;
        bool ok=OperatingSystem.IsWindows() ? GetFileInformationByHandle(h,out var win) && win.Links==1 &&
            string.Equals(Actual(h),file.Name,StringComparison.OrdinalIgnoreCase) :
            OperatingSystem.IsLinux() && Statx(h.DangerousGetHandle().ToInt32(),"",0x1000,4,out var unix)==0 && unix.Links==1;
        if(!ok)throw new IOException("文件身份不明或存在硬链接");
    }
    internal static FileStream ReadLocked(string name,bool replace=false){
        Local(name);
        var file=new FileStream(name,FileMode.Open,FileAccess.Read,replace?FileShare.Read|FileShare.Delete:FileShare.Read);
        try{VerifyIdentity(file);return file;}catch{file.Dispose();throw;}
    }
    internal static string Digest(FileStream s){
        s.Position=0;return Convert.ToHexStringLower(SHA256.HashData(s));
    }
    internal static IDisposable PinLocal(string folder){
        Local(folder);
        if(!Directory.Exists(folder))throw new IOException("找不到独立目录");
        if(OperatingSystem.IsLinux())return new SafeFileHandle(IntPtr.Zero,false);
        var h=Pin(folder);
        try{
            if(h.IsInvalid || !string.Equals(Actual(h),Path.TrimEndingDirectorySeparator(folder),StringComparison.OrdinalIgnoreCase))
                throw new IOException("目录身份异常");
            return h;
        }catch{h.Dispose();throw;}
    }
    internal static void NewFolder(string path){
        Local(path);
        if(!(OperatingSystem.IsWindows()?CreateDirectoryW(path,IntPtr.Zero):OperatingSystem.IsLinux() && Mkdir(path,448)==0))
            throw new IOException("无法独占创建目录，请检查权限或更换名称");
    }
    // Every published chart, including the first snapshot, goes through SaveCopy.
    internal void Publish(string destination,Action verify,bool snapshot=false){
        lock(commit){
            var bytes=current;var stamp=Revision;var hash=Chart.Info.Hash;
            var name=Path.GetFullPath(destination);Local(name);
            if(!name.EndsWith(".mgxc",StringComparison.OrdinalIgnoreCase) ||
               Path.GetFileName(name).IndexOfAny(Path.GetInvalidFileNameChars())>=0 || Path.Exists(name))
                throw new IOException("只允许全新 .mgxc 文件名，禁止覆盖或使用别名");
            using var origin=ReadLocked(Source);
            var parent=Path.GetDirectoryName(name)!;
            using var directory=PinLocal(parent);
            if(Protected(parent,Source))throw new IOException("请选择原谱和封版工程以外的独立目录");
            void Verify(){
                var external=Digest(origin);
                if(external!=Original.Info.Hash)
                    throw new IOException($"源谱已变更，已保留工作状态 · 基线 {Original.Info.Hash[..10]} / 本地 {hash[..10]} / 外部 {external[..10]}");
                if(stamp!=Revision || current!=bytes || Path.Exists(name))throw new IOException("修订或路径已变化，请使用新名称重试");
                verify();
            }
            Verify();
            var candidate=Chart.Parse(bytes,out _);
            var writer=new Core(bytes,candidate);Same(bytes,writer.Build());
            var txn=Path.Combine(parent,".chuni-"+Guid.NewGuid().ToString("N"));
            NewFolder(txn);
            var temp=Path.Combine(txn,"revision.mgxc");
            try{
                using var pinned=PinLocal(txn);
                if(Path.Exists(temp))throw new IOException("临时路径冲突");
                Same(bytes,writer.Save(temp,Source));
                Local(temp);
                using(var stream=new FileStream(temp,FileMode.Open,FileAccess.ReadWrite,FileShare.Read|FileShare.Delete)){
                    VerifyIdentity(stream);stream.Flush(true);
                }
                using var readLock=ReadLocked(temp,true);
                Same(bytes,File.ReadAllBytes(temp));
                var loaded=Chart.Read(temp);
                if(loaded.Info.Hash!=hash || loaded.Info.Format!=Original.Info.Format || loaded.Difficulty!=Original.Difficulty)
                    throw new InvalidDataException("回读不一致");
                Verify();
                File.Move(temp,name,false);
                if(snapshot)File.SetAttributes(name,File.GetAttributes(name)|FileAttributes.ReadOnly);
            }finally{
                try{Directory.Delete(txn,false);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    public void Export(string destination){
        lock(commit){
            var name=Path.GetFullPath(destination);
            for(var dir=Directory.GetParent(name);dir!=null;dir=dir.Parent)
                if(File.Exists(Path.Combine(dir.FullName,"project.json")) && Directory.Exists(Path.Combine(dir.FullName,".editor"))
                   && !(Owner!=null && Under(name,Owner.Exports)))throw new IOException("请在当前工程 exports 或独立目录另存");
            Owner?.CheckExport(name);
            Publish(name,()=>Owner?.Verify());
            if(Owner==null)saved=Chart.Info.Hash;
            LastExport=name;
        }
    }
}
