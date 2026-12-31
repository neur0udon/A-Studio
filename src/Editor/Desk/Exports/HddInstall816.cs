using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32.SafeHandles;

namespace AStudio;

internal static partial class HddExport816
{
    internal static void CheckDestination(string root,Options spec,CancellationToken token,IProgress<string>? progress=null) =>
        new InstallTarget(spec,token,progress).Run(root,null,null);

    internal static string InstallNew(string root,string source,Options spec,
        IReadOnlyDictionary<string,string> hashes,CancellationToken token,IProgress<string>? progress=null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(hashes);
        token.ThrowIfCancellationRequested();
        // Serialize the scan and publish across editor instances, including
        // installs that use different Option names for the same music ID.
        using var gate=new Mutex(false,@"Local\AStudio.HddExport816.Install");
        try{
            if(!gate.WaitOne(0))throw new IOException("另一个编辑器正在安装曲包，请稍后重试。");
        }catch(AbandonedMutexException){ /* We now own the mutex. Rescan from disk. */ }
        try{return new InstallTarget(spec,token,progress).Run(root,source,hashes);}
        finally{gate.ReleaseMutex();}
    }

    sealed class InstallTarget(Options spec,CancellationToken token,IProgress<string>? progress)
    {
        int inspected;
        readonly string music=$"music{spec.Id:D4}",cue=$"cueFile{spec.Id:D6}";
        const StringComparison IgnoreCase=StringComparison.OrdinalIgnoreCase;
        const FileAttributes Unsafe=FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Device;

        sealed class Pins : IDisposable
        {
            readonly List<IDisposable> held=[];
            public T Keep<T>(T item) where T:IDisposable {held.Add(item);return item;}
            public void Dispose(){for(int i=held.Count-1;i>=0;i--)held[i].Dispose();}
        }

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,
            uint creation,uint flags,IntPtr template);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CreateDirectoryW(string path,IntPtr security);
        [StructLayout(LayoutKind.Explicit,Size=52)]
        struct EntryInfo {
            [FieldOffset(0)] public FileAttributes Attributes;
            [FieldOffset(40)] public uint Links;
        }
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle handle,out EntryInfo info);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle handle,int kind,byte[] data,uint length);

        // Open each component from an already pinned parent. Never follow
        // the last component, even if it changed after enumeration.
        static SafeFileHandle? Open(string path,bool directory=true,bool optional=false,bool rename=false)
        {
            const uint readAttributes=0x80,renameAccess=0x10080,readFile=0x80000000;
            const uint noFollow=0x00200000,backupSemantics=0x02000000;
            var h=CreateFileW(@"\\?\"+path,directory?(rename?renameAccess:readAttributes):readFile,
                directory?3u:1u,IntPtr.Zero,3,directory?noFollow|backupSemantics:noFollow,IntPtr.Zero);
            if(h.IsInvalid){
                int error=Marshal.GetLastWin32Error();
                h.Dispose();
                if(optional&&error is 2 or 3)return null;
                throw new IOException($"无法打开曲库路径（Windows {error}） {path}");
            }
            if(!GetFileInformationByHandle(h,out var info)||(info.Attributes&Unsafe)!=0||
                info.Attributes.HasFlag(FileAttributes.Directory)!=directory||(!directory&&!optional&&info.Links!=1)){
                h.Dispose();
                throw new IOException($"曲库路径包含链接、离线文件或类型异常的条目 {path}");
            }
            return h;
        }
        static string PinPath(string path,Pins pins)
        {
            path=Path.TrimEndingDirectorySeparator(path.Replace('/',Path.DirectorySeparatorChar));
            if(!OperatingSystem.IsWindows()||!Environment.Is64BitProcess||path.Length<3||
                !char.IsAsciiLetter(path[0])||path[1..3]!=@":\"||path.AsSpan(3).Contains(':')||
                Path.GetFullPath(path)!=path||new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable))
                throw new IOException("请选择本地磁盘上的完整目录路径。");
            string current=path[..3];
            pins.Keep(Open(current)!);
            if(path.Length>3)foreach(string part in path[3..].Split(Path.DirectorySeparatorChar)){
                if(part.Length==0||part.TrimEnd(' ','.')!=part)throw new IOException("目录名包含路径别名。");
                current=Path.Combine(current,part);
                pins.Keep(Open(current)!);
            }
            return current;
        }
        static SafeFileHandle NewFolder(string path,bool rename=false)
        {
            if(!CreateDirectoryW(@"\\?\"+path,IntPtr.Zero))
                throw new IOException($"无法新建独立曲包目录（Windows {Marshal.GetLastWin32Error()}） {path}");
            return Open(path,rename:rename)!;
        }

        static readonly XmlReaderSettings Settings=new(){
            XmlResolver=null,DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=1024*1024
        };
        static XElement? Metadata(string path,string kind)
        {
            using var h=Open(path,false,true);
            if(h==null)return null;
            using var stream=new FileStream(h,FileAccess.Read);
            try{
                using var reader=XmlReader.Create(stream,Settings);
                var xml=XElement.Load(reader);
                if(xml.Name==kind+"Data")return xml;
            }catch(XmlException e){throw new InvalidDataException($"曲库 XML 无法解析 {path}",e);}
            throw new InvalidDataException($"曲库 XML 类型异常 {path}");
        }
        static int Id(XElement? field,string path) =>
            int.TryParse(field?.Element("id")?.Value,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)
                ?n:throw new InvalidDataException($"曲库 XML 编号缺失或无效 {path}");
        bool Match(string? value,string prefix) => value!=null&&value.StartsWith(prefix,IgnoreCase)&&
            int.TryParse(value.AsSpan(prefix.Length),NumberStyles.None,CultureInfo.InvariantCulture,out int n)&&n==spec.Id;
        void Scan(string pack,string kind)
        {
            string folder=Path.Combine(pack,kind);
            using var pin=Open(folder,optional:true);
            if(pin==null)return;
            bool song=kind=="music";
            foreach(var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos()){
                token.ThrowIfCancellationRequested();
                if(Match(entry.Name,"music")||Match(entry.Name,"cueFile"))
                    throw new IOException($"曲号或 Cue ID {spec.Id} 已被占用 {entry.FullName}");
                if(entry is not DirectoryInfo)continue;
                using var leaf=Open(entry.FullName);
                string path=Path.Combine(entry.FullName,song?"Music.xml":"CueFile.xml");
                var xml=Metadata(path,song?"Music":"CueFile");
                if(xml==null)continue;
                if(++inspected%128==0)progress?.Report($"正在检查曲号 {spec.Id} 和目录 {spec.Option}，已核对 {inspected} 条曲库记录…");
                var name=xml.Element("name");
                var cueRef=song?xml.Element("cueFileName"):name;
                var key=((string?)cueRef?.Element("str"))?.Trim();
                if(Id(name,path)==spec.Id||Match(((string?)xml.Element("dataName"))?.Trim(),kind)||
                    (song&&cueRef!=null&&Id(cueRef,path)==spec.Id)||Match(key,"music")||Match(key,"cueFile"))
                    throw new IOException($"曲号或 Cue ID {spec.Id} 已在曲库中使用 {path}");
            }
        }
        static bool CustomTag(string pack)
        {
            string tags=Path.Combine(pack,"releaseTag"),item=Path.Combine(tags,"releaseTag000099");
            using var folder=Open(tags,optional:true);
            if(folder==null)return false;
            using var leaf=Open(item,optional:true);
            if(leaf==null)return false;
            string path=Path.Combine(item,"ReleaseTag.xml");
            var tag=Metadata(path,"ReleaseTag");
            var name=tag?.Element("name");
            string? label=((string?)name?.Element("str")??(string?)tag?.Element("titleName"))?.Trim();
            if(Id(name,path)!=99||label is not ("自制譜" or "自制谱" or "自製譜" or "自製谱"))
                throw new InvalidDataException($"99 号分类与自制谱分类不符 {path}");
            return true;
        }
        bool Catalog(string data,string option)
        {
            bool foundTag=false,existing=false;
            foreach(string parent in new[]{data,option})
            foreach(var entry in new DirectoryInfo(parent).EnumerateFileSystemInfos()){
                token.ThrowIfCancellationRequested();
                if(parent==data&&(entry.Name.Length!=4||!entry.Name.StartsWith("A",IgnoreCase)||
                    !entry.Name.All(char.IsAsciiLetterOrDigit)))continue;
                // A canceled copy is retained outside the four-character Option namespace.
                if(parent==option&&entry.Name.Length==46&&entry.Name.StartsWith(".astudio-",StringComparison.Ordinal)&&
                    entry.Name.EndsWith(".part",StringComparison.Ordinal)&&Guid.TryParseExact(entry.Name.AsSpan(9,32),"N",out _))continue;
                if(entry.Name.Equals(spec.Option,IgnoreCase)){
                    if(parent!=option||entry is not DirectoryInfo||existing||entry.Name!=spec.Option)
                        throw new IOException($"Option 名称 {spec.Option} 已被占用 {entry.FullName}");
                    existing=true;
                    continue;
                }
                if(entry is not DirectoryInfo)continue;
                using var pack=Open(entry.FullName);
                foundTag|=CustomTag(entry.FullName);
                Scan(entry.FullName,"music");
                Scan(entry.FullName,"cueFile");
            }
            if(!foundTag)throw new IOException("未找到已有的 99 号自制谱分类，请检查所选的 2.50 游戏目录。");
            return existing;
        }

        string[] Folders => ["music",@"music\"+music,"cueFile",@"cueFile\"+cue];
        string[] Files => [ $@"music\{music}\Music.xml",$@"music\{music}\{spec.Id:D4}_{spec.Difficulty:D2}.c2s",
            $@"music\{music}\CHU_UI_Jacket_{spec.Id:D4}.dds",$@"cueFile\{cue}\CueFile.xml",
            $@"cueFile\{cue}\{music}.acb",$@"cueFile\{cue}\{music}.awb" ];

        // Descend only into the four expected directories. The manifest
        // never supplies path components, including for an existing package.
        Dictionary<string,FileStream> Inspect(string root,IReadOnlyDictionary<string,string>? hashes,Pins pins)
        {
            var folders=Folders.ToHashSet(StringComparer.Ordinal);
            var files=Files.ToHashSet(StringComparer.Ordinal);
            var inputs=new Dictionary<string,FileStream>(StringComparer.Ordinal);
            void Visit(string relative){
                foreach(string item in Directory.EnumerateFileSystemEntries(Path.Combine(root,relative))){
                    token.ThrowIfCancellationRequested();
                    string key=Path.Combine(relative,Path.GetFileName(item));
                    if(folders.Remove(key)){pins.Keep(Open(item)!);Visit(key);continue;}
                    if(!files.Remove(key))throw new IOException($"曲包目录有额外条目，已保留原状 {item}");
                    var file=pins.Keep(new FileStream(pins.Keep(Open(item,false)!),FileAccess.Read));
                    if(file.Length==0)throw new IOException($"曲包文件为空 {item}");
                    if(hashes!=null){
                        byte[] digest=SHA256.HashDataAsync(file,token).AsTask().GetAwaiter().GetResult();
                        if(!Convert.ToHexString(digest).Equals(hashes[key],IgnoreCase))
                            throw new IOException($"曲包文件与清单不一致，已保留原状 {item}");
                        file.Position=0;
                    }
                    inputs.Add(key,file);
                }
            }
            Visit("");
            if(folders.Count+files.Count!=0)throw new IOException($"曲包目录缺少配套文件 {root}");
            return inputs;
        }

        static void Publish(SafeFileHandle stage,string target)
        {
            // x64 FILE_RENAME_INFO. ReplaceIfExists stays false. The handle
            // still identifies the exact sibling directory we created.
            byte[] name=Encoding.Unicode.GetBytes(@"\\?\"+target);
            byte[] request=new byte[20+name.Length+2];
            BinaryPrimitives.WriteInt32LittleEndian(request.AsSpan(16),name.Length);
            name.CopyTo(request,20);
            if(!SetFileInformationByHandle(stage,3,request,(uint)request.Length))
                throw new IOException($"无法发布曲包（Windows {Marshal.GetLastWin32Error()}），未替换已有文件。");
        }

        internal string Run(string root,string? source,IReadOnlyDictionary<string,string>? hashes)
        {
            token.ThrowIfCancellationRequested();
            if(spec.Id is <1000 or >9999||spec.Difficulty is <0 or >3||spec.Option is not {Length:4}||
                spec.Option[0]!='A'||spec.Option.Any(c=>!char.IsAsciiLetterUpper(c)&&!char.IsAsciiDigit(c)))
                throw new InvalidDataException("曲号、难度或 Option 名称无效。");
            if(hashes!=null&&(hashes.Count!=6||!Files.ToHashSet(StringComparer.Ordinal).SetEquals(hashes.Keys)||
                hashes.Values.Any(v=>v is not {Length:64}||!v.All(char.IsAsciiHexDigit))))
                throw new InvalidDataException("曲包需要六个指定文件及各自的 SHA-256 校验值。");
            using var pins=new Pins();
            root=PinPath(root,pins);
            string data=Path.Combine(root,"data"),bin=Path.Combine(root,"bin"),option=Path.Combine(bin,"option");
            pins.Keep(Open(bin)!);pins.Keep(Open(option)!);pins.Keep(Open(data)!);
            string target=Path.Combine(option,spec.Option);
            bool existing=Catalog(data,option);
            Dictionary<string,FileStream>? inputs=null;
            if(source!=null){
                source=PinPath(source,pins);
                if(Path.GetFileName(source)!=spec.Option)throw new IOException("源曲包目录与选定的 Option 名称不符。");
                inputs=Inspect(source,hashes,pins);
            }
            if(existing){
                pins.Keep(Open(target)!);
                Inspect(target,hashes,pins);
                return target;
            }
            if(inputs==null)return target;
            token.ThrowIfCancellationRequested();
            progress?.Report($"曲库检查完成，正在写入 {spec.Option} 并回读校验…");
            string stage=Path.Combine(option,$".astudio-{Guid.NewGuid():N}.part");
            using var created=NewFolder(stage,true);
            try{
                using(var children=new Pins()){
                    foreach(string dir in Folders)children.Keep(NewFolder(Path.Combine(stage,dir)));
                    foreach(var (key,file) in inputs){
                        token.ThrowIfCancellationRequested();
                        using var output=new FileStream(Path.Combine(stage,key),FileMode.CreateNew,FileAccess.Write,FileShare.None);
                        file.CopyToAsync(output,token).GetAwaiter().GetResult();
                        output.Flush(true);
                    }
                    Inspect(stage,hashes,children);
                }
                token.ThrowIfCancellationRequested();
                Publish(created,target);
                return target;
            }catch(OperationCanceledException e){
                throw new OperationCanceledException($"已取消安装，独立暂存目录已保留 {stage}",e,token);
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){
                throw new IOException($"{e.Message} 独立暂存目录已保留 {stage}",e);
            }
        }
    }
}
