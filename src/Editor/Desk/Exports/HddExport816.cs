using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace AStudio;

// The converter only sees a fresh MGXC and newly staged, explicitly named
// media. It never receives the library, original file names or installation path.
internal static partial class HddExport816
{
    internal sealed record Options(string Tool,string Option,int Id,string Title,string Artist,
        string Designer,int Difficulty,int Level,int LevelDecimal,string? Jacket,string? InstallRoot);
    internal sealed record Built(string Package,int Total,string Cover,IReadOnlyDictionary<string,string> Hashes,
        string? Installed=null,string? InstallError=null);
    internal const string ToolName="PenguinTools.CLI.exe";
    internal const string KnownTool="1D2126F24DFC1DEB9FC34E4D3818B76D8F8E0EB022DC5975754F71F6D11FB42F";
    internal static readonly string[] Difficulties=["BASIC","ADVANCED","EXPERT","MASTER"];
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;

    internal static void ValidateOptions(Options spec){
        if(spec.Id is <1000 or >9999)throw new InvalidDataException("曲号须为四位数字，范围 1000 至 9999。");
        if(spec.Option.Length!=4||spec.Option[0]!='A'||spec.Option.Any(c=>!char.IsAsciiLetterUpper(c)&&!char.IsAsciiDigit(c)))
            throw new InvalidDataException("目录名须为 A 开头的四位大写字母或数字，例如 AX12。");
        if(spec.Difficulty is <0 or >3||spec.Level is <1 or >15||spec.LevelDecimal is not (0 or 70))
            throw new InvalidDataException("请选择难度，等级可填 1 到 15 或附加 +。");
        if(string.IsNullOrWhiteSpace(spec.Title))throw new InvalidDataException("请填写曲名。");
        foreach(var s in new[]{spec.Title,spec.Artist,spec.Designer}){
            if(s.Length>80||s.Any(char.IsControl))
                throw new InvalidDataException("曲名、曲师、谱师各限 80 字，不可含换行或制表符。");
            System.Xml.XmlConvert.VerifyXmlChars(s);
        }
        if(!Path.IsPathFullyQualified(spec.Tool)||spec.Tool.StartsWith(@"\\",StringComparison.Ordinal)||
           !string.Equals(Path.GetFileName(spec.Tool),ToolName,StringComparison.OrdinalIgnoreCase)||!File.Exists(spec.Tool))
            throw new FileNotFoundException("请选择本机的 PenguinTools.CLI.exe。");
    }

    // Keep the selected binary pinned while invoking it. Paths read from
    // portable preferences alone must never cause an arbitrary binary to run.
    static FileStream PinTool(string path,string expected){
        var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        try{
            if(file.Length is <1024 or >536870912||
               Convert.ToHexString(SHA256.HashData(file))!=expected)
                throw new IOException("转换工具已变化，请重新选择并确认。");
            return file;
        }catch{file.Dispose();throw;}
    }

    static async Task<JsonElement> InvokeConverter(string tool,string work,CancellationToken token,params string[] args){
        token.ThrowIfCancellationRequested();
        var start=new ProcessStartInfo(tool){
            WorkingDirectory=work,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
        };
        foreach(var arg in args)start.ArgumentList.Add(arg);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        using var job=Process.Start(start)??throw new IOException("无法启动本地转换器。");
        using var reg=timeout.Token.Register(()=>{
            try{if(!job.HasExited)job.Kill(entireProcessTree:true);}catch(InvalidOperationException){}
            catch(System.ComponentModel.Win32Exception){}
        });
        // The CLI writes JSON lines and may write to both pipes. Drain both
        // concurrently even when the retained diagnostic reaches its limit.
        static async Task<string> Drain(StreamReader reader){
            var sb=new StringBuilder();
            var chunk=new char[4096];int n;
            while((n=await reader.ReadAsync(chunk))!=0){
                if(sb.Length<1024*1024)sb.Append(chunk,0,n);
            }
            return sb.ToString();
        }
        var stdout=Drain(job.StandardOutput);var stderr=Drain(job.StandardError);
        await job.WaitForExitAsync();
        string output=await stdout,err=await stderr;
        token.ThrowIfCancellationRequested();
        if(timeout.IsCancellationRequested)throw new TimeoutException("转换器超过 3 分钟未完成，已停止本次转换。");
        string phase=args[0]+" "+args[1];
        string Short(string input)=>input.Length>240?input[..240]+"…":input;
        foreach(string line in output.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Reverse()){
            if(!line.StartsWith('{'))continue;
            using var j=JsonDocument.Parse(line);
            var root=j.RootElement;
            if(!root.TryGetProperty("type",out var kind)||kind.GetString()!="result")continue;
            if(job.ExitCode!=0||!root.TryGetProperty("success",out var ok)||!ok.GetBoolean()){
                string message=root.TryGetProperty("message",out var msg)?msg.ToString():err;
                throw new IOException(phase+" 转换失败。"+Short(message));
            }
            if(root.GetProperty("operation").GetString()!=args[0]+"."+args[1])
                throw new InvalidDataException("转换工具的结果与本次任务不匹配。");
            if(root.TryGetProperty("diagnostics",out var diagnostics)&&diagnostics.ValueKind==JsonValueKind.Array)
                foreach(var d in diagnostics.EnumerateArray()){
                    var key=d.GetProperty("message").GetProperty("key").GetString();
                    if(key=="diag.c2s.parent_not_resolved")
                        throw new InvalidDataException("C2S 回读发现未挂靠的 AIR，请返回互通检查。");
                    if(d.TryGetProperty("severity",out var sev)&&string.Equals(sev.ToString(),"error",StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("转换器报告错误。"+key);
                }
            return root.GetProperty("data").Clone();
        }
        throw new IOException(phase+" 没有返回可识别的结果。"+Short(string.IsNullOrWhiteSpace(err)?output:err));
    }

    // The converter currently writes DIFFICULT 0 even with --difficulty-id.
    // Only replace that header, leaving all control points and judgments intact.
    static void SaveDifficulty(string input,string chart,int slot){
        if(new FileInfo(input).Length is <32 or >67108864)throw new InvalidDataException("C2S 长度异常。");
        var text=File.ReadAllText(input,new UTF8Encoding(false,true));
        var lines=text.ReplaceLineEndings("\n").Split('\n');
        int edited=0;
        for(int i=0;i<lines.Length;i++){
            if(!lines[i].StartsWith("DIFFICULT\t",StringComparison.Ordinal))continue;
            if(i>20||!int.TryParse(lines[i].AsSpan(10),NumberStyles.None,Inv,out _))
                throw new InvalidDataException("C2S 难度标记无效。");
            lines[i]="DIFFICULT\t"+slot.ToString("00",Inv);edited++;
        }
        if(edited!=1)throw new InvalidDataException("C2S 只能有一个难度标记。");
        WriteNew(chart,Encoding.UTF8.GetBytes(string.Join('\n',lines)));
    }
    static void WriteNew(string path,byte[] bytes){
        using var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        f.Write(bytes);
    }
    // Called on a worker with the exact inspected chart and immutable song
    // binding. The active document and live store are never edited here.
    internal static async Task<Built> Build(Options spec,string toolHash,byte[] chart,ProjectSound813.State sound,
        string exports,IProgress<string>? status,CancellationToken token){
        ValidateOptions(spec);
        token.ThrowIfCancellationRequested();
        if(sound.Song==null)throw new InvalidDataException("请先在音量面板选择工程音频。");
        using var tool=PinTool(spec.Tool,toolHash);
        string id=spec.Id.ToString(Inv),key=spec.Id.ToString("D6",Inv),dif=spec.Difficulty.ToString("D2",Inv);
        if(spec.InstallRoot!=null){
            status?.Report("检查 2.50 自制谱分类、曲号和目录…");
            CheckDestination(spec.InstallRoot,spec,token,status);
        }
        var pins=new List<SafeFileHandle>();
        string? work=null;
        try{
            string root=DeskExports.PinDirectory(exports,pins);
            string version=$"hdd-{id}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}"[..31];
            string output=Path.Combine(root,version);
            if(Directory.Exists(output))throw new IOException("本次导出目录已存在，请重试。");
            work=Directory.CreateTempSubdirectory("astudio-hdd-").FullName;
            // Conversion and cancellation never leave partial charts under exports.
            string stage=Path.Combine(work,"package");
            string input=Path.Combine(work,"source.mgxc"),converted=Path.Combine(work,"draft.c2s");
            string bundle=Path.Combine(stage,spec.Option);
            string music=Path.Combine(bundle,"music","music"+id),cue=Path.Combine(bundle,"cueFile","cueFile"+key);
            string c2s=Path.Combine(music,id+"_"+dif+".c2s");
            WriteNew(input,chart);
            status?.Report("生成 C2S 并回读物件与难度…");
            var args=new List<string>{"chart","convert",input,converted,"--no-progress","--no-insert-blank-measure",
                "--song-id",id,"--difficulty-id",spec.Difficulty.ToString(Inv)};
            if(spec.Designer.Length!=0)args.Add("--designer="+spec.Designer);
            await InvokeConverter(spec.Tool,work,token,args.ToArray());
            Directory.CreateDirectory(music);
            Directory.CreateDirectory(cue);
            SaveDifficulty(converted,c2s,spec.Difficulty);
            int total=CheckChart(c2s,spec.Difficulty);
            var read=await InvokeConverter(spec.Tool,work,token,"chart","inspect",c2s);
            var meta=read.GetProperty("metadata");
            if(!read.GetProperty("notesParsed").GetBoolean()||meta.GetProperty("difficultyId").GetInt32()!=spec.Difficulty)
                throw new InvalidDataException("C2S 物件或难度回读失败。");
            double bpm=meta.GetProperty("bgmInitialBpm").GetDouble();
            int num=meta.GetProperty("bgmInitialNumerator").GetInt32(),den=meta.GetProperty("bgmInitialDenominator").GetInt32();
            if(!double.IsFinite(bpm)||bpm<=0||num<=0||den<=0)
                throw new InvalidDataException("C2S 初始 BPM 或拍号无效。");
            status?.Report("读取工程音频，准备封面…");
            string audio=ProjectSound813.AudioPath(sound);
            var (image,cover)=StageCover(work,spec.Jacket,audio);
            await InvokeConverter(spec.Tool,work,token,"jacket","convert-file",image,
                Path.Combine(music,"CHU_UI_Jacket_"+id+".dds"));
            status?.Report("按编辑器的 Offset 对齐歌曲并生成试听…");
            var wav=Path.Combine(work,"aligned.wav");
            double length=AlignWave(audio,sound.OffsetMs,wav,token);
            double bar=240d*num/(den*bpm);
            double start=Math.Min(35*bar,length*.35);
            double end=Math.Min(start+Math.Min(24*bar,30),length);
            string audioOut=Directory.CreateDirectory(Path.Combine(work,"audio")).FullName;
            await InvokeConverter(spec.Tool,work,token,"audio","convert-file",wav,audioOut,"--song-id",id,
                "--manual-offset","0","--initial-bpm",bpm.ToString(Inv),"--initial-numerator",num.ToString(Inv),
                "--initial-denominator",den.ToString(Inv),"--preview-start",start.ToString("0.######",Inv),
                "--preview-stop",end.ToString("0.######",Inv));
            foreach(string ext in new[]{"acb","awb"}){
                string filename="music"+id+"."+ext;
                File.Copy(Path.Combine(audioOut,"cueFile"+key,filename),Path.Combine(cue,filename));
            }
            status?.Report("核对曲包的 6 个文件和判定统计…");
            WriteMetadata(bundle,spec);
            var hashes=ValidatePackage(bundle,spec,total);
            string report=$"{spec.Title}  ·  {id}  ·  {Difficulties[spec.Difficulty]} {spec.Level}"+(spec.LevelDecimal==70?"+":"")+
                $"\r\n{total} 判定   ·   BPM {bpm}   ·   {num}/{den}\r\nOffset {sound.OffsetMs} ms 已对音频应用一次。封面使用{cover}。\r\n"+
                $"适用 2.50.0 和已配置的 99 自制譜分类。手动安装时只复制 {spec.Option} 文件夹到 bin\\option，曲号或目录冲突时请改号。\r\n"+
                $"谱面输入 SHA256  {LabFiles.Digest(chart)}\r\n音频输入 SHA256  {sound.AudioHash}\r\n"+
                string.Join("\r\n",hashes.Select(pair=>pair.Value+"  "+pair.Key));
            WriteNew(Path.Combine(stage,"readme.txt"),Encoding.UTF8.GetBytes(report));
            token.ThrowIfCancellationRequested();
            if(string.Equals(Path.GetPathRoot(stage),Path.GetPathRoot(output),StringComparison.OrdinalIgnoreCase)){
                Directory.Move(stage,output);
            }else{
                // Portable workspaces may be on a different volume from Windows TEMP.
                string copy=Path.Combine(root,"pending-"+Guid.NewGuid().ToString("N"));
                string part=Path.Combine(copy,spec.Option);
                foreach(string relative in hashes.Keys){
                    string dest=Path.Combine(part,relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    File.Copy(Path.Combine(bundle,relative),dest);
                }
                WriteNew(Path.Combine(copy,"readme.txt"),Encoding.UTF8.GetBytes(report));
                var verified=ValidatePackage(part,spec,total);
                if(hashes.Any(kv=>verified[kv.Key]!=kv.Value))throw new IOException("曲包跨盘复制校验失败。");
                Directory.Move(copy,output);
            }
            string package=Path.Combine(output,spec.Option);
            var built=new Built(package,total,cover,hashes);
            if(spec.InstallRoot==null)return built;
            status?.Report("曲包已导出，正在安装到所选目录…");
            return Install(built,spec,token,status);
        }finally{
            for(int i=pins.Count-1;i>=0;i--)pins[i].Dispose();
            // Only this invocation's private temporary inputs and tool outputs.
            if(work!=null)try{Directory.Delete(work,true);}
                catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    internal static Built Install(Built built,Options spec,CancellationToken token,IProgress<string>? status=null){
        if(spec.InstallRoot==null)throw new InvalidDataException("请选择 2.50 游戏目录。");
        try{
            string path=InstallNew(spec.InstallRoot,built.Package,spec,built.Hashes,token,status);
            return built with{Installed=path,InstallError=null};
        }catch(Exception e)when(e is not OutOfMemoryException){
            return built with{Installed=null,InstallError=e is OperationCanceledException&&!e.Message.Contains("暂存")?
                "安装已取消。":e.Message};
        }
    }
}
