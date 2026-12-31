using System.Text.Json;
namespace M11;

public static class Paths
{
    public static void Check(string path)
    {
        var full=Path.GetFullPath(path);
        if(full.Contains("UMIGURI",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("已排除的来源，无法载入。");
        // Check every component on every call, including ancestors of a new file.
        // One attribute query covers both files and directories. Only absent
        // components are allowed to be missing. Access and I/O errors propagate.
        for(string? p=full; p!=null;p=Path.GetDirectoryName(p)){
            FileAttributes attributes;
            try{attributes=File.GetAttributes(p);}
            catch(FileNotFoundException){continue;}
            catch(DirectoryNotFoundException){continue;}
            if((attributes & FileAttributes.ReparsePoint)!=0)
                throw new IOException($"不读取链接或重解析点 · {p}");
        }
    }
    public static string[] Catalog(string dir)
    {
        Check(dir);
        var files=Directory.EnumerateFiles(dir,"*.mgxc",SearchOption.TopDirectoryOnly)
            .Where(x=>!x.Contains("UMIGURI",StringComparison.OrdinalIgnoreCase))
            .OrderBy(x=>Path.GetFileName(x),StringComparer.OrdinalIgnoreCase).ToArray();
        if(files.Length==0)throw new InvalidDataException("该目录没有可用的 .mgxc 难度谱");
        return files;
    }
    public static string Name(string d)=>d switch{
        "0"=>"Basic","1"=>"Advanced","2"=>"Expert","3"=>"Master","4"=>"Ultima",_=>d.Length==0?"未标记难度":"难度 "+d};
    public static string Audio(string chart,string reference,string? mapped)
    {
        if(!string.IsNullOrWhiteSpace(mapped)){Check(mapped);return mapped;}
        if(string.IsNullOrWhiteSpace(reference))return "";
        var parent=Path.GetDirectoryName(Path.GetFullPath(chart))!;
        if(Path.IsPathRooted(reference))return "";
        var target=Path.GetFullPath(reference,parent);
        if(!target.StartsWith(Path.TrimEndingDirectorySeparator(parent)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            return "";
        Check(target);
        return target;
    }
}
public sealed record View(long Tick=0,double Zoom=1,bool Perspective=false,bool Smooth=true)
{
    public View Bound(Chart chart)=>this with{
        Tick=Math.Clamp(Tick,Math.Min(0L,(long)chart.Nodes[0].Tick),Math.Max(0L,(long)chart.Last)),
        Zoom=double.IsFinite(Zoom)?Math.Clamp(Zoom,.25,8):1};
    public double Range=>4320/Zoom;
}
public sealed record Session(string Source,string Song,string Difficulty,string SHA256,View View,string? LinkedAudio);
public sealed record Opened(string Source,Chart Chart,View View,string? LinkedAudio,bool Restored,string Notice)
{
    public string AudioStatus()
    {
        try{
            var path=Paths.Audio(Source,Chart.Audio,LinkedAudio);
            if(path.Length==0)return string.IsNullOrWhiteSpace(Chart.Audio)?"谱面未指定音频":"需手动定位 · "+Chart.Audio;
            return (File.Exists(path)?"已定位 · ":"缺失或改名 · ")+Path.GetFileName(path);
        }catch(Exception e){return "音频不可用 · "+e.Message;}
    }
    public Opened Link(string path)
    {
        Paths.Check(path);
        if(!File.Exists(path)) throw new FileNotFoundException("音频不存在，请重新选择");
        if(Path.GetExtension(path).ToLowerInvariant() is not (".wav" or ".ogg" or ".mp3"))
            throw new InvalidDataException("请选择 WAV、OGG 或 MP3 文件");
        return this with {LinkedAudio=Path.GetFullPath(path)};
    }
    public Session State()=>new(Source,Chart.SongId,Chart.Difficulty,Chart.Info.Hash,View,LinkedAudio);
}

// Each chart keeps its own fingerprint and position. Only validated opens replace Last.
public sealed class Workspace
{
    public string DirectoryPath {get;}
    public string StateFile=>Path.Combine(DirectoryPath,"session.json");
    public sealed record Book(int Schema, string Last, Session[] Items);
    Book book=new(1,"",[]);
    public string? Warning {get;}
    public string Last=>book.Last;
    public Workspace(string dir)
    {
        DirectoryPath=Path.GetFullPath(dir);
        Paths.Check(DirectoryPath);
        if(!File.Exists(StateFile))return;
        try
        {
            Paths.Check(StateFile);
            var state=JsonSerializer.Deserialize<Book>(File.ReadAllText(StateFile));
            if(state is not {Schema:1,Last:not null,Items:not null} || state.Items.Any(x=>x?.View==null || string.IsNullOrEmpty(x.Source))
              || !state.Items.Any(x=>x.Source==state.Last))throw new InvalidDataException("会话版本或字段无效");
            book=state;
        }
        catch(Exception ex){Warning="会话读取失败，请重新选谱 · "+ex.Message;}
    }
    static bool Same(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    public Opened Open(string source)
    {
        source=Path.GetFullPath(source);
        Paths.Check(source);
        if(Directory.Exists(source))
        {
            var files=Paths.Catalog(source);
            source=files.FirstOrDefault(p=>Same(p,Last))??files.FirstOrDefault(p=>Path.GetFileName(p).Contains("Master",StringComparison.OrdinalIgnoreCase))??files[0];
        }
        if(!Same(Path.GetExtension(source),".mgxc"))throw new InvalidDataException("请选择 .mgxc 文本谱、二进制谱或单曲文件夹");
        var chart=Chart.Read(source);
        var old=book.Items.FirstOrDefault(x=>Same(x.Source,source));
        bool match=old!=null && old.SHA256==chart.Info.Hash && old.Difficulty==chart.Difficulty && old.Song==chart.SongId;
        string notice=match?"指纹一致，已恢复会话":old==null?"结构校验通过":"指纹已变化，已重置视图与音频关联";
        return new(source,chart,match?old!.View.Bound(chart):new(),match?old!.LinkedAudio:null,match,notice);
    }
    public void Save(Opened item)
    {
        if(Same(Path.GetDirectoryName(item.Source)!,DirectoryPath))throw new IOException("工作区须与谱面目录分开");
        var state=new Book(1,item.Source,book.Items.Where(x=>!Same(x.Source,item.Source)).Prepend(item.State()).Take(64).ToArray());
        Directory.CreateDirectory(DirectoryPath);
        Paths.Check(StateFile);
        string temp=Path.Combine(DirectoryPath,Guid.NewGuid().ToString("N")+".tmp");
        File.WriteAllText(temp,JsonSerializer.Serialize(state,new JsonSerializerOptions{WriteIndented=true}));
        File.Move(temp,StateFile,true);
        book=state;
    }
}
