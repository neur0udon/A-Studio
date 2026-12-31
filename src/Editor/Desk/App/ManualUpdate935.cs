using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AStudio;

// A user-initiated, side-by-side update. Never execute anything from the input,
// change the current installation or put a working copy into the update feed.
internal static class ManualUpdate935
{
    internal sealed record Package(string ZipPath,string DisplayVersion,Version Version,
        long Size,string Sha256,bool FromManifest);
    internal static Version Current=>typeof(ManualUpdate935).Assembly.GetName().Version!;
    internal const string FolderName="A Studio 更新";
    const string Run="MVP-A-work/a-studio-04/runs/desk";
    const string Tools="Release/"+Run+"/tools/";
    const string Build="Release/build.json",Sums="Release/SHA256SUMS.txt",Launcher="A Studio.exe";
    const int MaxZip=256<<20,MaxOutput=512<<20;
    static readonly JsonDocumentOptions JsonOptions=new(){AllowDuplicateProperties=false,MaxDepth=16};
    static void Require(bool ok,string why){
        if(!ok)throw new InvalidDataException(why);
    }
    static Version VersionOf(string value){
        var match=Regex.Match(value,@"\AR([0-9]{1,4})\.([0-9]{1,4})(?:\.([0-9]{1,4}))?(?:\.fix([0-9]{1,4}))?\z");
        Require(match.Success,"版本号无法识别。请选择 A Studio 110 的正式更新包。");
        int Part(int i)=>match.Groups[i].Success?int.Parse(match.Groups[i].Value):0;
        return new Version(Part(1),Part(2),Part(3),Part(4));
    }
    static string Text(JsonElement obj,string key)=>obj.GetProperty(key).GetString()??"";
    static string Sha(string value){
        Require(value.Length==64&&value.All(char.IsAsciiHexDigit),"更新包校验值格式错误。");
        return value.ToLowerInvariant();
    }
    static FileStream Open(string path,long max){
        var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536);
        if(f.Length>0&&f.Length<=max)return f;
        f.Dispose();
        throw new InvalidDataException("文件过大或为空，请重新选择。");
    }
    internal const string RepositoryId="1519864951";
    internal const string Online="https://github.com/neur0udon/A-Studio/releases/latest/download/";
    const string OnlineApi="https://api.github.com/repositories/"+RepositoryId+"/releases/latest";
    static readonly HttpClient Http=new(new HttpClientHandler{
        AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false
    }){Timeout=Timeout.InfiniteTimeSpan};
    sealed class HttpStatusException(int code):IOException($"GitHub 返回 HTTP {code}。请稍后再试，或选择本地更新包。"){
        internal int Code=>code;
    }
    static bool IsOnlineUrl(string value)=>value.StartsWith("https://github.com/",StringComparison.Ordinal);
    static bool IsAssetHost(string host)=>host is "release-assets.githubusercontent.com"
        or "objects.githubusercontent.com" or "github-releases.githubusercontent.com";
    static bool HasRepositoryId(Uri address)=>
        address.AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries).Contains(RepositoryId,StringComparer.Ordinal);
    // Only the binary release feed and its immutable repository-ID index.
    // Never send paths, chart data, account details or auth headers.
    static HttpResponseMessage Download(string url,bool api,CancellationToken token){
        var address=new Uri(url);
        for(int step=0;step<5;step++){
            Require(address.IsAbsoluteUri&&address.Scheme==Uri.UriSchemeHttps&&address.IsDefaultPort&&
                address.UserInfo.Length==0&&(api?address.Host=="api.github.com":address.Host=="github.com"||IsAssetHost(address.Host)),
                "更新地址跳转到了不受支持的站点。");
            using var request=new HttpRequestMessage(HttpMethod.Get,address);
            request.Headers.UserAgent.ParseAdd("A-Studio/110");
            if(api)request.Headers.Accept.ParseAdd("application/vnd.github+json");
            request.Headers.CacheControl=new(){NoCache=true};
            var reply=Http.Send(request,HttpCompletionOption.ResponseHeadersRead,token);
            if(reply.StatusCode==System.Net.HttpStatusCode.OK){
                if(api||IsAssetHost(address.Host)&&HasRepositoryId(address))return reply;
                reply.Dispose();
                throw new InvalidDataException("更新源的仓库 ID 校验未通过。");
            }
            using(reply){
                if((int)reply.StatusCode is 301 or 302 or 303 or 307 or 308&&reply.Headers.Location is {} location){
                    address=new Uri(address,location);continue;
                }
                throw new HttpStatusException((int)reply.StatusCode);
            }
        }
        throw new IOException("更新地址重定向次数过多。");
    }
    static void Fetch(string url,Stream target,long limit,bool api,CancellationToken token){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(limit<=262144?18:300));
        try{
            using var reply=Download(url,api,timeout.Token);
            Require(reply.Content.Headers.ContentLength is not long count||count>0&&count<=limit,"下载大小超出限制。");
            using var input=reply.Content.ReadAsStream(timeout.Token);
            byte[] buffer=new byte[65536];
            long total=0;
            for(;;){
                int n=input.ReadAsync(buffer.AsMemory(),timeout.Token).AsTask().GetAwaiter().GetResult();
                if(n==0)break;
                Require((total+=n)<=limit,"下载大小超出限制。");
                target.Write(buffer,0,n);
            }
            target.Position=0;
        }catch(OperationCanceledException)when(!token.IsCancellationRequested){
            throw new IOException("连接 GitHub 超时，请检查网络或选择本地更新包。");
        }catch(HttpRequestException e){
            throw new IOException("无法连接 GitHub，请检查网络或选择本地更新包。",e);
        }
    }
    static Package ParseManifest(Stream f,Func<string,string> zipOf){
        using var doc=JsonDocument.Parse(f,JsonOptions);
        var m=doc.RootElement;
        Require(m.GetProperty("schema").GetInt32()==1&&Text(m,"product")=="A Studio"&&
            m.GetProperty("edition").GetInt32()==110&&Text(m,"platform")=="win-x64",
            "这份更新清单不适用于 A Studio 110 Windows x64。");
        string display=Text(m,"displayVersion");
        var version=VersionOf(display);
        long size=m.GetProperty("size").GetInt64();
        string name=Text(m,"package");
        Require(version.ToString()==Text(m,"version")&&name==$"A110-{display}-Clean-win-x64.zip"&&size is >0 and <=MaxZip,
            "清单中的版本、包名或大小不匹配。");
        return new(zipOf(name),display,version,size,Sha(Text(m,"sha256")),true);
    }
    static Package ManifestByRepositoryId(CancellationToken token){
        using var index=new MemoryStream();
        Fetch(OnlineApi,index,262144,true,token);
        using var doc=JsonDocument.Parse(index,JsonOptions);
        var assets=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var item in doc.RootElement.GetProperty("assets").EnumerateArray()){
            string name=Text(item,"name"),url=Text(item,"browser_download_url");
            if(name.Length>0&&IsOnlineUrl(url))assets[name]=url;
        }
        if(!assets.TryGetValue("latest.json",out string? manifestUrl))
            throw new InvalidDataException("发布页缺少 latest.json。");
        using var manifest=new MemoryStream();
        Fetch(manifestUrl,manifest,16384,false,token);
        return ParseManifest(manifest,name=>assets.TryGetValue(name,out string? zipUrl)
            ?zipUrl:throw new InvalidDataException("发布页缺少对应的纯净 ZIP。"));
    }
    static Package OnlineManifest(CancellationToken token){
        try{
            using var direct=new MemoryStream();
            Fetch(Online+"latest.json",direct,16384,false,token);
            return ParseManifest(direct,name=>Online+name);
        }catch(Exception primary)when(!token.IsCancellationRequested&&
            (primary is InvalidDataException||primary is HttpStatusException s&&s.Code is 404 or 410)){
            return ManifestByRepositoryId(token);
        }
    }
    static Package Manifest(string file,CancellationToken token){
        if(file==Online)return OnlineManifest(token);
        using var f=Open(file,16384);
        return ParseManifest(f,name=>Path.Combine(Path.GetDirectoryName(file)!,name));
    }
    static string CopyAndHash(Stream input,Stream? output,long expected,CancellationToken token){
        using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=System.Buffers.ArrayPool<byte>.Shared.Rent(81920);
        long length=0;
        try{
            while(true){
                token.ThrowIfCancellationRequested();
                int n=input.Read(buffer);
                if(n==0)break;
                length+=n;
                Require(length<=expected,"更新文件长度超出清单。");
                h.AppendData(buffer,0,n);
                output?.Write(buffer,0,n);
            }
            Require(length==expected,"更新包不完整，请等待同步完成或重新下载。");
            return Convert.ToHexStringLower(h.GetHashAndReset());
        }finally{System.Buffers.ArrayPool<byte>.Shared.Return(buffer);}
    }
    static byte[] Small(ZipArchive zip,string name,int max){
        var entry=zip.GetEntry(name)??throw new InvalidDataException("纯净包缺少 "+name);
        Require(entry.Length>0&&entry.Length<=max,"包内清单大小异常。");
        using var input=entry.Open();
        byte[] bytes=new byte[checked((int)entry.Length)];
        input.ReadExactly(bytes);
        Require(input.ReadByte()==-1,"包内清单长度异常。");
        return bytes;
    }
    static JsonDocument ReadBuild(ZipArchive zip){
        var doc=JsonDocument.Parse(Small(zip,Build,2<<20),JsonOptions);
        try{
            var m=doc.RootElement;
            Require(Text(m,"name")=="A110-"+Text(m,"revision")+"-Clean"&&Text(m,"assembly")=="AStudio.Desk"&&
                Text(m,"runRoot")==Run&&Text(m,"verdict")=="PASS"&&Text(m,"production")=="LOCKED"&&
                !m.GetProperty("smoke").GetBoolean()&&m.GetProperty("formalCells").GetInt32()==0&&
                m.GetProperty("selfContained").GetBoolean(),"请选择 A Studio 110 的完整纯净版 ZIP。");
            return doc;
        }catch{doc.Dispose();throw;}
    }
    internal static Package Inspect(string source,CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(source==Online)return Manifest(Online,token);
        string path=Path.GetFullPath(source);
        if(Directory.Exists(path)||!Path.HasExtension(path))path=Path.Combine(path,"latest.json");
        if(string.Equals(Path.GetFileName(path),"latest.json",StringComparison.OrdinalIgnoreCase))return Manifest(path,token);
        Require(path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase),"请选择更新文件夹、latest.json 或纯净 ZIP。");
        using var file=Open(path,MaxZip);
        string hash=CopyAndHash(file,null,file.Length,token);
        file.Position=0;
        using var zip=new ZipArchive(file,ZipArchiveMode.Read);
        using var build=ReadBuild(zip);
        string display=Text(build.RootElement,"revision");
        var result=new Package(path,display,VersionOf(display),file.Length,hash,false);
        var index=Path.Combine(Path.GetDirectoryName(path)!,"latest.json");
        if(File.Exists(index)){
            var listed=Manifest(index,token);
            if(string.Equals(listed.ZipPath,path,StringComparison.OrdinalIgnoreCase)){
                Require(listed.Sha256==hash&&listed.Size==file.Length&&listed.Version==result.Version,
                    "ZIP 与同目录的更新清单不一致，请重新获取。");
                return listed;
            }
        }
        return result;
    }

    static bool SafeEntry(string name){
        if(name is Launcher or "readme.txt" or Build or Sums)return true;
        string relative;
        if(name.StartsWith(Tools,StringComparison.Ordinal))relative=name[Tools.Length..];
        else if(name.StartsWith("Release/licenses/",StringComparison.Ordinal))relative=name["Release/licenses/".Length..];
        else return false;
        if(relative.Length is 0 or >150||relative[0]=='.'||relative[^1]=='.'||
            !relative.All(c=>char.IsAsciiLetterOrDigit(c)||c is '_' or '-' or '.'))return false;
        return !Regex.IsMatch(relative,@"\A(?:con|prn|aux|nul|com[0-9]|lpt[0-9])(?:\.|\z)",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    static void Extract(Stream input,string stage,Package pkg,CancellationToken token){
        using var zip=new ZipArchive(input,ZipArchiveMode.Read,true);
        Require(zip.Entries.Count is >3 and <=2048,"ZIP 文件数量异常。");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long size=0;
        foreach(var entry in zip.Entries){
            Require(SafeEntry(entry.FullName)&&names.Add(entry.FullName)&&
                (entry.ExternalAttributes&0x410)==0&&((entry.ExternalAttributes>>16)&0xF000)!=0xA000,
                "压缩包内含重复文件、非程序文件或不支持的路径，请使用原始纯净 ZIP。");
            Require(entry.Length>=0&&entry.Length<=MaxOutput-size,"解压后文件过大。");
            size+=entry.Length;
        }
        using var receipt=ReadBuild(zip);
        var meta=receipt.RootElement;
        Require(Text(meta,"revision")==pkg.DisplayVersion&&VersionOf(pkg.DisplayVersion)==pkg.Version,
            "构建版本与更新清单不符。");
        var pins=new Dictionary<string,string>(StringComparer.Ordinal){
            [Launcher]=Sha(Text(meta,"launcherSHA256")),["readme.txt"]=Sha(Text(meta,"readmeSHA256"))
        };
        byte[] sums=Small(zip,Sums,1<<20);
        pins[Sums]=LabFiles.Digest(sums);
        foreach(string line in Encoding.UTF8.GetString(sums).Split('\n',StringSplitOptions.RemoveEmptyEntries)){
            Require(line.Length>66&&line[64..66]=="  "&&pins.TryAdd("Release/"+line[66..].TrimEnd('\r'),Sha(line[..64])),
                "包内文件校验表不完整。");
        }
        Require(pins.Count==names.Count&&pins.ContainsKey(Build)&&pins.ContainsKey(Tools+"AStudio.Desk.dll")&&
            pins.ContainsKey(Tools+"AStudio.Desk.exe")&&pins.ContainsKey(Tools+"coreclr.dll"),"程序或运行库文件不完整。");
        var tools=meta.GetProperty("tools").EnumerateObject().ToDictionary(p=>Tools+p.Name,p=>p.Value.GetString());
        foreach(var entry in zip.Entries){
            token.ThrowIfCancellationRequested();
            string name=entry.FullName;
            if(!pins.TryGetValue(name,out string? expected)||name.StartsWith(Tools,StringComparison.Ordinal)&&
                (!tools.Remove(name,out var toolHash)||toolHash!=expected))throw new InvalidDataException("构建记录与文件清单不符。");
            string dest=Path.Combine(stage,name.Replace('/',Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            using var src=entry.Open();
            using var file=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            Require(CopyAndHash(src,file,entry.Length,token)==expected,"文件校验失败。"+entry.Name);
        }
        var app=AssemblyName.GetAssemblyName(Path.Combine(stage,Tools+"AStudio.Desk.dll"));
        Require(tools.Count==0&&app.Name=="AStudio.Desk"&&app.Version==pkg.Version,"程序版本与更新清单不符。");
    }

    const string Settings="Release/"+Run+"/data/prefs";
    internal static string AppRoot=>Path.GetFullPath(Path.Combine(LabFiles.RunRoot,@"..\..\..\..\.."));
    internal static string DefaultFeed(string root)=>Path.Combine(Path.GetDirectoryName(root)!,FolderName);

    static void CarryPreferences(string current,string stage,CancellationToken token){
        string source=Path.GetFullPath(Path.Combine(current,Settings));
        if(!Directory.Exists(source))return;
        Require(string.Equals(LocalPath.ResolveDirectory(source).FullName,source,StringComparison.OrdinalIgnoreCase),
            "旧版设置目录为链接，未复制设置。");
        var files=new DirectoryInfo(source).GetFiles("*.json",SearchOption.TopDirectoryOnly);
        string? latest=files.Select(f=>f.Name).Where(n=>Regex.IsMatch(n,@"\Adesk-[0-9]{6}\.json\z"))
            .OrderDescending(StringComparer.Ordinal).FirstOrDefault();
        string dest=Path.Combine(stage,Settings);
        foreach(var file in files){
            token.ThrowIfCancellationRequested();
            if(file.Name!=latest&&file.Name is not ("curves-r7.json" or "autosave-r813.json" or "volume-r81.json"
                or "hdd-last.json" or "update-source.json")&&!Regex.IsMatch(file.Name,@"\Ahdd-[a-f0-9]{20}\.json\z"))continue;
            Require((file.Attributes&FileAttributes.ReparsePoint)==0&&file.Length is >0 and <=65536,
                "偏好文件无法迁移。"+file.Name);
            Directory.CreateDirectory(dest);
            using var input=Open(file.FullName,65536);
            using var output=new FileStream(Path.Combine(dest,file.Name),FileMode.CreateNew,FileAccess.Write,FileShare.None);
            CopyAndHash(input,output,input.Length,token);
        }
    }

    internal static string Destination(string root,Package package)=>
        Path.Combine(Directory.GetParent(root)!.FullName,"A110-"+package.DisplayVersion);

    internal static string Install(Package package,string currentRoot,Version current,CancellationToken token){
        token.ThrowIfCancellationRequested();
        Require(package.Version==VersionOf(package.DisplayVersion)&&package.Version>current,"相同或更早的版本无需安装。");
        string root=LocalPath.ResolveDirectory(currentRoot).FullName;
        string parent=Directory.GetParent(root)?.FullName??throw new IOException("请将程序放在本地可写的文件夹中。");
        string destination=Destination(root,package);
        if(Path.Exists(destination))throw new IOException("目标文件夹已存在，未覆盖。"+destination);
        bool online=IsOnlineUrl(package.ZipPath);
        if(online||package.FromManifest){
            string index=online?Online:Path.Combine(Path.GetDirectoryName(package.ZipPath)!,"latest.json");
            if(Manifest(index,token)!=package)throw new IOException("更新清单已变化，请重新检查。");
        }
        // A temporary local file avoids hundreds of seeks across a network share.
        // Only this private copy is opened as a ZIP. Keep the installed folder unchanged.
        string stage=Path.Combine(parent,".astudio-"+Guid.NewGuid().ToString("N"));
        if(Path.Exists(stage))throw new IOException("无法创建临时更新目录。");
        Directory.CreateDirectory(stage);
        bool published=false;
        try{
            using(var cache=new FileStream(Path.Combine(stage,"package.tmp"),FileMode.CreateNew,FileAccess.ReadWrite,
                FileShare.None,81920,FileOptions.DeleteOnClose)){
                string digest;
                if(online){
                    Fetch(package.ZipPath,cache,package.Size,false,token);
                    digest=CopyAndHash(cache,null,package.Size,token);
                }else{
                    using var source=Open(package.ZipPath,MaxZip);
                    digest=CopyAndHash(source,cache,package.Size,token);
                }
                Require(digest==Sha(package.Sha256),
                    "ZIP 的 SHA-256 校验失败，请重新获取更新包。");
                cache.Position=0;
                Extract(cache,stage,package,token);
            }
            CarryPreferences(root,stage,token);
            token.ThrowIfCancellationRequested();
            Directory.Move(stage,destination);
            published=true;
            return destination;
        }finally{
            if(!published&&Directory.Exists(stage)&&
                string.Equals(LocalPath.ResolveDirectory(stage).FullName,stage,StringComparison.OrdinalIgnoreCase))
                Directory.Delete(stage,true);
        }
    }
}
