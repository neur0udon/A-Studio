using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
namespace AStudio;

// All names except two validated identifiers are generated here. Directory handles
// deny rename/delete from path validation through commit. Only for the Windows lab.
internal sealed class VaultFiles : IDisposable
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle,StringBuilder path,uint length,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateDirectoryW(string name,IntPtr security);
    [StructLayout(LayoutKind.Explicit,Size=52)]
    struct Info { [FieldOffset(40)] public uint Links; }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle,out Info info);

    readonly List<SafeFileHandle> pins=[];
    readonly FileStream writer;
    internal string DirectoryPath {get;}
    internal const int Limit=64*1024*1024;
    internal static string Digest(byte[] data)=>Convert.ToHexStringLower(SHA256.HashData(data));
    internal static string Identifier(string value){
        if(value is not { Length: >=1 and <=32 } || !value.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_'))
            throw new ChartEditException("PATH","难度或实验副本名只接受 1–32 位 ASCII 字母、数字、连字符、下划线");
        return value;
    }
    static void Identity(SafeFileHandle handle,string path,bool file){
        // The only valid answer is the requested path prefixed with \\?\.
        // A larger answer is a mismatch, so no MAX_PATH-sized allocation per pin.
        var buf=new StringBuilder(checked(path.Length+8));
        uint n=GetFinalPathNameByHandleW(handle,buf,(uint)buf.Capacity,0);
        if(n==0 || n>=buf.Capacity || !buf.ToString().Equals(@"\\?\"+path,StringComparison.OrdinalIgnoreCase) ||
            (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 ||
            file && (!GetFileInformationByHandle(handle,out var info)||info.Links!=1))
            throw new ChartEditException("PATH","无法确认目录或文件唯一身份");
    }
    void Pin(string path){
        var h=CreateFileW(path,0,3,IntPtr.Zero,3,0x02000000,IntPtr.Zero);
        pins.Add(h);
        if(h.IsInvalid)throw new IOException("无法锁定独立实验目录");
        Identity(h,path,false);
    }
    internal VaultFiles(string root,string track,bool fresh){
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("仅用于 Windows x64 隔离实验");
        string boundary=Path.TrimEndingDirectorySeparator(Path.GetFullPath(LabFiles.RunRoot));
        string path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if(!Path.IsPathFullyQualified(root) || path.Length<3 || path[2..].Contains(':') ||
           !path.Equals(Path.TrimEndingDirectorySeparator(root),StringComparison.OrdinalIgnoreCase) ||
           !path.StartsWith(boundary+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new ChartEditException("PATH","工作目录超出本次实验或存在路径别名");
        LabFiles.GuardFolder(path);
        DirectoryPath=Path.Combine(path,"track-"+Identifier(track));
        try{
            Pin(boundary);
            string next=boundary;
            foreach(string segment in Path.GetRelativePath(boundary,path).Split(Path.DirectorySeparatorChar)){
                next=Path.Combine(next,segment);Pin(next);
            }
            if(fresh&&!CreateDirectoryW(DirectoryPath,IntPtr.Zero))
                throw new IOException("难度目录已存在或不可创建，未覆盖");
            Pin(DirectoryPath);
            writer=OpenFile("owner.lock",fresh?FileMode.CreateNew:FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        }catch{Dispose();throw;}
    }
    internal string At(string name){
        if(name!=Path.GetFileName(name)||name is "." or ".." or ""||name.Contains(':'))
            throw new ChartEditException("PATH","期望单个文件名");
        return Path.Combine(DirectoryPath,name);
    }
    FileStream OpenFile(string name,FileMode mode,FileAccess access,FileShare share){
        var path=At(name);
        // The archive fence holds every generation open through final publication.
        // Never retain a per-handle read cache for the entire history.
        var file=new FileStream(path,mode,access,share,bufferSize:1);
        try{Identity(file.SafeFileHandle,path,true);return file;}
        catch{file.Dispose();throw;}
    }
    static byte[] ReadAll(FileStream file){
        if(file.Length is <1 or >Limit)throw new InvalidDataException("缺少完整数据或文件超过实验上限");
        file.Position=0;
        byte[] data=new byte[(int)file.Length];file.ReadExactly(data);return data;
    }
    internal byte[] Owner(){
        Identity(writer.SafeFileHandle,writer.Name,true);
        return ReadAll(writer);
    }
    internal void InitOwner(byte[] bytes){
        if(writer.Length!=0)throw new IOException("难度身份已存在");
        writer.Write(bytes);writer.Flush(true);
        if(!Owner().AsSpan().SequenceEqual(bytes))throw new IOException("难度身份回读不符");
    }
    internal FileStream Guard(string name,string? hash=null,bool moving=false){
        var file=OpenFile(name,FileMode.Open,FileAccess.Read,moving?FileShare.Read|FileShare.Delete:FileShare.Read);
        try{
            if(hash!=null && (file.Length is <1 or >Limit ||
                Convert.ToHexStringLower(SHA256.HashData(file))!=hash))
                throw new ChartEditException("EXTERNAL","基线或版本发生外部更改，请保留双方并重新打开");
            file.Position=0;
            return file;
        }catch{file.Dispose();throw;}
    }
    internal byte[] Read(string name,string? hash=null){
        using var f=Guard(name);
        var bytes=ReadAll(f);
        if(hash!=null&&Digest(bytes)!=hash)
            throw new ChartEditException("EXTERNAL","版本或日志与已提交摘要不符");
        return bytes;
    }
    // Failed stages deliberately stay unreferenced. Never delete or reuse a part.
    internal void Publish(string name,string expected,Action<FileStream> fill,Action? beforeMove=null){
        string destination=At(name);
        if(Path.Exists(destination))throw new IOException("目标已存在，拒绝覆盖");
        string part="pending-"+Guid.NewGuid().ToString("N")+Path.GetExtension(name);
        using(var s=OpenFile(part,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
            fill(s);s.Flush(true);
            if(Digest(ReadAll(s))!=expected)throw new IOException("独占写入回读不符");
        }
        using var frozen=Guard(part,expected,true);
        beforeMove?.Invoke();
        Identity(frozen.SafeFileHandle,At(part),true);
        // The final name must still be free when the kernel executes the rename.
        File.Move(At(part),destination,false);
        Identity(frozen.SafeFileHandle,destination,true);
        using var check=Guard(name,expected);
    }
    internal void Publish(string name,byte[] bytes,Action? beforeMove=null)=>
        Publish(name,Digest(bytes),s=>s.Write(bytes),beforeMove);
    public void Dispose(){
        writer?.Dispose();
        for(int i=pins.Count-1;i>=0;i--)pins[i].Dispose();
        pins.Clear();
    }
}
