using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AStudio;

// Resolve the extraction directory before any workbench globals are read.
// The fixed Release subtree is checked separately and must never be redirected.
internal static class LocalPath
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,FileShare share,IntPtr security,
        FileMode creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle,StringBuilder name,uint size,uint flags);
    internal static string Physical(SafeFileHandle handle){
        var name=new StringBuilder(32768);
        uint n=GetFinalPathNameByHandleW(handle,name,(uint)name.Capacity,0);
        if(n==0||n>=name.Capacity)throw new IOException("无法确定文件或目录的实际位置");
        string full=name.ToString();
        if(!full.StartsWith(@"\\?\",StringComparison.Ordinal)||full.Length<7||
           !char.IsAsciiLetter(full[4])||full[5]!=':'||full[6]!='\\')
            throw new IOException("请使用有本地盘符的硬盘或可写移动盘");
        return full[4..];
    }
    // Request metadata only. Explorer may have a thumbnail database locked for I/O.
    internal static SafeFileHandle OpenIdentity(string path,bool directory){
        const uint backupSemantics=0x02000000;
        var handle=CreateFileW(path,0,FileShare.ReadWrite|FileShare.Delete,IntPtr.Zero,
            FileMode.Open,directory?backupSemantics:0,IntPtr.Zero);
        if(!handle.IsInvalid)return handle;
        int error=Marshal.GetLastWin32Error();
        handle.Dispose();
        throw new IOException("无法访问程序文件或目录："+path,new System.ComponentModel.Win32Exception(error));
    }
    internal static DirectoryInfo ResolveDirectory(string path){
        using var handle=OpenIdentity(path,true);
        return new DirectoryInfo(Physical(handle));
    }
}

internal static class LabFiles
{
    // Suppress beforefieldinit so an alias can never be cached before ResolveToolPath.
    internal static readonly string RunRoot;
    static LabFiles(){RunRoot=new DirectoryInfo(AppContext.BaseDirectory).Parent!.FullName;}
    internal const string Core="@Chuni.Core@";
    internal const string Model="@Chuni.Browse@";
    internal static string SeedHash(string layout)=>layout switch {
        "B"=>"ef4ea5dd9e7290ea92a93a19e1d1bc4863ee14c44642b87f167cc399d02764f4",
        "T"=>"0acab0d42a0be6fb7cc3207a2d0026936371903c40ea42c1af447a8f94c76610",
        "G"=>"9ba97b02b67d487d1c70a142b7a904c9f88409ac0dd3ac8015a0a26907cd13c2",
        _=>throw new ChartEditException("FORMAT","只接受实验模板 B、T、G")
    };
    [StructLayout(LayoutKind.Explicit,Size=52)]
    struct Identity{[FieldOffset(40)] public uint Links;}
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle,out Identity id);
    internal static void GuardFolder(string path){
        var actual=Path.GetFullPath(path);
        if(!Path.IsPathFullyQualified(path)||!actual.StartsWith(RunRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)
            ||actual[2..].Contains(':'))throw new IOException("实验目录外禁止写入");
        // Release and everything below it must be ordinary local directories.
        // A hydrated, non-redirecting metadata tag above that boundary is OK.
        bool outside=false;
        var release=new DirectoryInfo(RunRoot).Parent?.Parent?.Parent?.Parent?.FullName;
        for(DirectoryInfo? p=new(actual);p!=null;p=p.Parent){
            if(!p.Exists||p.Attributes.HasFlag(FileAttributes.Offline))
                throw new IOException("目录不存在或尚未下载到本地："+p.Name);
            if(p.Attributes.HasFlag(FileAttributes.ReparsePoint)&&
               (!outside||!string.Equals(LocalPath.ResolveDirectory(p.FullName).FullName,p.FullName,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("工作台内部存在链接，或目录实际位置已改变："+p.Name);
            if(p.Name=="Release"&&string.Equals(p.FullName,release,StringComparison.OrdinalIgnoreCase))outside=true;
        }
    }
    internal static void GuardFile(string path){
        if(!Path.IsPathFullyQualified(path)||path[2..].Contains(':')||Path.GetFullPath(path)!=path||
            Path.GetFileName(path).TrimEnd(' ','.')!=Path.GetFileName(path))
            throw new IOException("文件路径不是规范的本地文件名");
        GuardFolder(Path.GetDirectoryName(path)!);
    }
    internal static void CheckHandle(FileStream stream){
        GuardFile(stream.Name);
        CheckIdentity(stream.SafeFileHandle,stream.Name);
    }
    internal static void CheckShellFile(string path){
        GuardFile(path);
        using var handle=LocalPath.OpenIdentity(path,false);
        CheckIdentity(handle,path);
    }
    static void CheckIdentity(SafeFileHandle h,string path){
        if(!string.Equals(LocalPath.Physical(h),path,StringComparison.OrdinalIgnoreCase)
          ||!GetFileInformationByHandle(h,out var info)||info.Links!=1)
            throw new IOException("文件身份、链接数或实际路径不符");
    }
    internal static JsonDocument ReadBuildRecord(){
        string home=new DirectoryInfo(RunRoot).Parent!.Parent!.Parent!.Parent!.FullName;
        string receipt=Path.Combine(home,"build.json");
        if(!File.Exists(receipt)||File.GetAttributes(receipt).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("缺少构建记录 Release\\build.json 或该文件为链接");
        using var file=new FileStream(receipt,FileMode.Open,FileAccess.Read,FileShare.Read);
        CheckIdentity(file.SafeFileHandle,file.Name);
        return JsonDocument.Parse(file);
    }
    internal static string Digest(byte[] raw)=>Convert.ToHexStringLower(SHA256.HashData(raw));
    internal static byte[] Source(string layout){
        var pin=SeedHash(layout);
        // Read-only compatibility data for older exports. It never creates a library entry.
        using var f=typeof(LabFiles).Assembly.GetManifestResourceStream("AStudio.Origin."+layout)
            ??throw new InvalidDataException("缺少旧版工程来源");
        if(f.Length>4096)throw new IOException("输入并非预定模板");
        var b=new byte[(int)f.Length];f.ReadExactly(b);
        if(Digest(b)!=pin)throw new IOException("实验模板已变更");
        return b;
    }
    internal static void Validate(){
        var d=new DirectoryInfo(RunRoot);
        if(!OperatingSystem.IsWindows()||!Environment.Is64BitProcess||d.Parent?.Name!="runs"||
           d.Parent?.Parent?.Name!="a-studio-04"||d.Parent?.Parent?.Parent?.Name!="MVP-A-work"||
           new DirectoryInfo(AppContext.BaseDirectory).Name!="tools")
            throw new IOException("工作台目录结构不完整，或当前系统不是 Windows x64");
        if(new DriveInfo(Path.GetPathRoot(RunRoot)!).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new IOException("请将程序解压到可写的本地硬盘或移动盘");
        GuardFolder(AppContext.BaseDirectory);
        if(Digest(File.ReadAllBytes(typeof(M11.Chart).Assembly.Location))!=Model||
           Digest(File.ReadAllBytes(typeof(Chuni.Core.FormatDetector).Assembly.Location))!=Core)
            throw new InvalidDataException("依赖与封版不一致");
        foreach(string f in new[]{"B","T","G"})Source(f);
    }
    internal static readonly JsonSerializerOptions Json=new(){
        Converters={new System.Text.Json.Serialization.JsonStringEnumConverter(null,false)},
        WriteIndented=true, UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    internal static void Write<T>(string file,T value){
        GuardFile(file);
        using var f=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        CheckHandle(f); JsonSerializer.Serialize(f,value,Json); f.Flush(true);
    }
}
