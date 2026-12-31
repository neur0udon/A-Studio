using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using System.Runtime.InteropServices;
namespace AStudio;

internal sealed class DeskApplication : Application
{
    // Keep the Studio Latin face. Resolve the editor's other scripts via
    // Avalonia's cached system faces before Skia's per-character matcher.
    // The latter retains a fresh font name table on every fallback in 11.3.9.
    internal static FontManagerOptions FontOptions()=>new(){
        FontFallbacks=[
            new(){FontFamily=new("Microsoft YaHei UI")},
            new(){FontFamily=new("Yu Gothic UI")},
            new(){FontFamily=new("Segoe UI Emoji")},
            new(){FontFamily=new("Segoe UI Symbol")},
            new(){FontFamily=new("Segoe UI")},
            new(){FontFamily=new("Malgun Gothic")},
            new(){FontFamily=new("Microsoft YaHei")},
            new(){FontFamily=new("SimSun")},
            new(){FontFamily=new("SimSun-ExtB")},
            new(){FontFamily=new("Microsoft JhengHei UI")}
        ]
    };
    public override void Initialize(){
        RequestedThemeVariant=ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        EditorFonts.Install();
        Resources["ContentControlThemeFontFamily"]=EditorFonts.Family;
    }
    public override void OnFrameworkInitializationCompleted(){
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime app){
            DeskProgram.Progress("打开工作台");
            var editor=new DesktopWindow();
            app.MainWindow=editor;
            editor.Opened+=(_,_)=>Avalonia.Threading.Dispatcher.UIThread.Post(editor.PromptProject932);
        }
        base.OnFrameworkInitializationCompleted();
    }
}

internal static class DeskProgram
{
    internal static string Child(string root,string name,bool fresh=false){
        LabFiles.GuardFolder(root==LabFiles.RunRoot?AppContext.BaseDirectory:root);
        if(name!=Path.GetFileName(name)||name is ".." or "." or "")throw new IOException("仅限实验目录");
        var full=Path.Combine(root,name);
        if(fresh&&Directory.Exists(full))throw new IOException("保留已有运行 "+full);
        Directory.CreateDirectory(full);LabFiles.GuardFolder(full);return full;
    }
    internal static string Data=>Path.Combine(LabFiles.RunRoot,"data");
    internal static string Results=>Path.Combine(LabFiles.RunRoot,"results");
    // Accept aliases above Release only. Resolve them before building any store
    // path, then prove the exact names and directory types inside the package.
    static void ResolveToolPath(){
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("请在 Windows x64 上运行");
        string input=Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var dir=new DirectoryInfo(input);
        string[] proof={"Release","MVP-A-work","a-studio-04","runs","desk","tools"};
        for(int i=proof.Length-1;i>=0;--i){
            if(!string.Equals(dir.Name,proof[i],StringComparison.OrdinalIgnoreCase)||dir.Parent==null)
                throw new IOException("工作台路径不完整，缺少目录 "+proof[i]);
            dir=dir.Parent;
        }
        dir=LocalPath.ResolveDirectory(dir.FullName);
        foreach(string part in proof){
            var actual=dir.EnumerateDirectories(part,SearchOption.TopDirectoryOnly).SingleOrDefault();
            if(actual==null||actual.Name!=part||actual.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("程序内部目录缺失、名称不符或为链接："+part);
            dir=actual;
        }
        if(!string.Equals(LocalPath.ResolveDirectory(input).FullName,dir.FullName,StringComparison.OrdinalIgnoreCase))
            throw new IOException("程序目录的实际位置不匹配");
        if(input!=dir.FullName)AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY",dir.FullName+Path.DirectorySeparatorChar);
    }
    // Successful starts leave no trace files. Write the last stage only on failure.
    static string stage="定位程序目录";
    internal static void Progress(string value)=>stage=value=="opened"?"运行工作台":value;
    static readonly HashSet<string> ShellMetadata=new(StringComparer.OrdinalIgnoreCase){
        "desktop.ini","Thumbs.db","ehthumbs.db","ehthumbs_vista.db",".DS_Store"
    };
    static void CheckRoot(){
        LabFiles.Validate();
        var run=new DirectoryInfo(LabFiles.RunRoot);
        if(run.Name!="desk")throw new IOException("工作台目录名称应为 desk");
        using var data=LabFiles.ReadBuildRecord();
        var id=data.RootElement;
        if(id.GetProperty("verdict").GetString()!="PASS"||id.GetProperty("assembly").GetString()!="AStudio.Desk"||
           id.GetProperty("production").GetString()!="LOCKED"||id.GetProperty("smoke").GetBoolean()||
           id.GetProperty("formalCells").GetInt32()!=0||id.GetProperty("runRoot").GetString()!="MVP-A-work/a-studio-04/runs/desk")
            throw new InvalidDataException("程序构建记录与工作台不匹配");
        var files=id.GetProperty("tools").EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.GetString());
        if(!files.ContainsKey("AStudio.Desk.dll")||!files.ContainsKey("AStudio.Desk.exe"))
            throw new InvalidDataException("程序文件清单不完整");
        foreach(var entry in new DirectoryInfo(AppContext.BaseDirectory).EnumerateFileSystemInfos()){
            if((entry.Attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
                throw new InvalidDataException("tools 内不允许子目录或链接："+entry.Name);
            if(!files.Remove(entry.Name,out var pin)){
                if(!ShellMetadata.Contains(entry.Name))
                    throw new InvalidDataException("tools 内有清单以外的文件："+entry.Name);
                LabFiles.CheckShellFile(entry.FullName);
                continue;
            }
            using var f=new FileStream(entry.FullName,FileMode.Open,FileAccess.Read,FileShare.Read);
            LabFiles.CheckHandle(f);
            if(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(f))!=pin)
                throw new InvalidDataException("程序文件校验失败："+entry.Name);
        }
        if(files.Count!=0)throw new InvalidDataException("缺少程序文件："+files.Keys.First());
        // Empty directories may not survive zip extraction.
        Progress("准备工作台目录");
        Child(LabFiles.RunRoot,"results");Child(LabFiles.RunRoot,"data");
    }
    internal static string? Log(string label,Exception error){
        try{
            string file=Path.Combine(Results,$"error-{label}-{Guid.NewGuid():N}.json");
            LabFiles.Write(file,new{time=DateTimeOffset.Now,stage,error=error.ToString(),production="LOCKED",formalCells=0});
            return file;
        }catch(Exception){return null;} // Diagnostics must not hide the original error.
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int MessageBoxW(IntPtr owner,string text,string title,uint flags);
    static void ShowFailure(Exception error,string? log){
        string hint=stage switch{
            "打开工作台" or "运行工作台"=>"请确认没有其他窗口正在使用同一工作台，并检查目录是否可写。",
            "准备工作台目录"=>"请检查解压目录的写入权限和剩余空间，确保 data 和 results 目录没有使用链接。",
            _=>"请将整个 ZIP 重新解压到本地可写的新文件夹，保留 A Studio.exe 和 Release 的相对位置。"
        };
        string detail=error.GetBaseException().Message;
        if(detail!=error.Message)detail=error.Message+"\n"+detail;
        string text="无法完成“"+stage+"”。\n\n"+detail+"\n\n"+hint;
        if(log!=null)text+="\n\n错误日志已保存到\n"+log;
        MessageBoxW(IntPtr.Zero,text,stage=="运行工作台"?"A Studio · 运行失败":"A Studio · 启动失败",0x10);
    }
    [STAThread]
    public static int Main(string[] args){
        bool verified=false;
        try{
            ResolveToolPath();
            Progress("校验程序文件");
            CheckRoot();verified=true;
            if(args is ["--verify-host"])return 0;
            if(args.Length!=0){Test(args);return 0;}
            Progress("初始化图形界面");
            return Run(args);
        }catch(Exception e){
            string? log=verified?Log("main",e):null;
            if(args.Length==0&&OperatingSystem.IsWindows())ShowFailure(e,log);
            else Console.Error.WriteLine(e);
            return 1;
        }
    }
    // Keep Avalonia type loading and JIT inside Main's exception boundary.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Run(string[] args){
        var builder=AppBuilder.Configure<DeskApplication>().UseWin32().UseSkia()
          .With(DeskApplication.FontOptions())
          .With(new Win32PlatformOptions{RenderingMode=[Win32RenderingMode.AngleEgl,Win32RenderingMode.Software]});
        return builder.StartWithClassicDesktopLifetime(args);
    }
    static void Test(string[] args){
        if(args is ["--lanes"]){LaneTrials.Run();return;}
        if(args is ["--look"]){InspectTrials.Run();return;}
        if(args is ["--locate"]){LocateTrials.ReadWorkspace();return;}
        if(args is ["--locate-edges"]){LocateTrials.Edges();return;}
        if(args is ["--transfer-edges"]){TransferTrials.Edges();return;}
        if(args is ["--transfer","1" or "2" or "3" or "4"]){
            TransferTrials.Run(Child(Data,"transfer",args[1]=="1"),int.Parse(args[1]));return;
        }
        if(args is ["--align","1" or "2" or "3" or "4" or "5"]){
            AlignTrials.Run(Child(Data,"aligned",args[1]=="1"),int.Parse(args[1]));return;
        }
        if(args is ["--align-edges"]){AlignTrials.Edges();return;}
        if(args is ["--pattern","1" or "2" or "3" or "4"]){
            PatternTrials.Run(Child(Data,"repeats",args[1]=="1"),int.Parse(args[1]));return;
        }
        if(args is ["--pattern-edges"]){PatternTrials.Edges();return;}
        if(args is ["--drag"]){DragTrials.Run();return;}
        if(args is ["--history"]){HistoryTrials.Run();return;}
        if(args is ["--edges"]){HistoryEdges.Run();return;}
        if(args is ["--capacity","B" or "T11-E" or "G10-E"]){BudgetTrial.Run(args[1]);return;}
        if(args is ["--multi","1" or "2" or "3" or "4" or "5"]){
            MultiTrials.Run(Child(Data,"multi",args[1]=="1"),int.Parse(args[1]));return;
        }
        if(args is ["--tails","1" or "2" or "3" or "4"]){
            TailTrials.Run(Child(Data,"tails",args[1]=="1"),int.Parse(args[1]));return;
        }
        if(args is ["--reopen","1" or "2" or "3"]){
            DeskReopen.Run(Child(Data,"reopen",args[1]=="1"),int.Parse(args[1]));return;
        }
        if(args is not ["--test"])throw new ArgumentException("仅允许无参数启动或内置验证");
        var tests=new (string Name,Action<string> Run)[]{
            ("commands",DeskCommands.Test),("keys",DeskKeys.Test),("prefs",DeskPrefs.Test),
            ("store",DeskStore.Test),("export-tests",DeskExports.Test),("checkpoint",DeskCheckpoint.Test),
            ("store-faults",DeskStoreFaults.Test),("pixels",DeskPixelProof.Test),("text",DeskTextProof.Test),
            ("stress",DeskStress.Test)
        };
        var rows=new List<object>();
        int failures=0;
        foreach(var (name,run) in tests){
            long start=Environment.TickCount64;
            try{
                var testFolder=name is "store" or "prefs"?name+"-tests":name;
                run(Child(Data,testFolder,true));
                rows.Add(new{name,ok=true,ms=Environment.TickCount64-start});
            }
            catch(Exception e){failures++;Log(name,e);rows.Add(new{name,ok=false,error=e.ToString()});}
        }
        int scale=DeskOverviewScale.Verify();
        int gestures=DeskGestureTests.Run(layout=>new Document(LabFiles.Source(layout)));
        LabFiles.Write(Path.Combine(Results,"tests.json"),new{verdict=failures==0?"PASS":"FAIL",failures,rows,
            scale,gestures,production="LOCKED",formalCells=0,denominator=18,merge=false,phaseB=false});
        if(failures!=0)throw new ApplicationException("未通过的模块 "+failures);
    }
}
