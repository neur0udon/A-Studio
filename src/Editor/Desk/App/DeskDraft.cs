using System.Globalization;
namespace AStudio;

// This optional descriptor selects an existing fixed template key. It never
// supplies a directory or changes the store, preference or export roots.
internal static class DeskDraft
{
    internal sealed record Draft(string id,string title,string track,string? parent,string createdUtc);

    // Stable namespacing for a draft and a template. This is an identity check, not a signature.
    internal static Guid Owner(string id,string track){
        if(!Identifier(id))throw new InvalidDataException("无效的归属编号");
        var tag=System.Text.Encoding.UTF8.GetBytes("AStudio/55/"+id+"/"+track);
        return new Guid(System.Security.Cryptography.SHA256.HashData(tag).AsSpan(0,16));
    }
    sealed record Seal(int schema,string id,string descriptor,string kit);
    static void VerifySeal(Draft draft,byte[] raw){
        string name=Path.Combine(DeskProgram.Data,"draft.seal");
        LabFiles.GuardFile(name);
        if(!File.Exists(name)||File.GetAttributes(name).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("草稿完成标记缺失或路径异常");
        using var pin=new FileStream(name,FileMode.Open,FileAccess.Read,FileShare.Read);
        LabFiles.CheckHandle(pin);
        if(pin.Length is <1 or >4096)throw new InvalidDataException("草稿完成标记长度无效");
        var bytes=new byte[(int)pin.Length];pin.ReadExactly(bytes);
        var tag=JsonSerializer.Deserialize<Seal>(bytes);
        if(tag==null||tag.schema!=2||tag.id!=draft.id||tag.kit==null||tag.kit.Length!=64||
           tag.kit.Any(c=>!char.IsAsciiHexDigitLower(c))||
           tag.descriptor!=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(raw))||
           !JsonSerializer.SerializeToUtf8Bytes(tag).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("草稿标记与说明不同");
        var store=Path.Combine(DeskProgram.Data,"store");
        LabFiles.GuardFolder(store);
        LabFiles.GuardFolder(Path.Combine(store,"track-"+draft.track));
        if(!File.Exists(Path.Combine(store,"desk.lock"))||!File.Exists(Path.Combine(store,"opened-"+draft.track+".json")))
            throw new InvalidDataException("草稿缺少起始谱面或存档标识");
        LabFiles.CheckHandle(pin);
    }
    static bool Identifier(string? text)=>Guid.TryParseExact(text,"N",out var id)&&
        id!=Guid.Empty&&text==id.ToString("N");

    static bool Utc(string? text)=>text!=null&&
        (text.EndsWith('Z')||text.EndsWith("+00:00",StringComparison.Ordinal))&&
        DateTimeOffset.TryParse(text,CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)&&
        date.Offset==TimeSpan.Zero;

    internal static Draft? Read(){
        string path=Path.Combine(DeskProgram.Data,"draft.json");
        LabFiles.GuardFile(path);
        // Only an absent file selects legacy startup. An unreadable descriptor,
        // a directory or a link must not silently fall back to a new B archive.
        string? entry=Directory.EnumerateFileSystemEntries(DeskProgram.Data,"draft.json").SingleOrDefault();
        if(entry==null){
            var project=new DirectoryInfo(LabFiles.RunRoot).Parent?.Parent?.Parent?.Parent?.Parent;
            if(Identifier(project?.Name)||Path.Exists(Path.Combine(DeskProgram.Data,"draft.seal")))
                throw new InvalidDataException("命名草稿缺少说明，请使用迁入与恢复");
            return null;
        }
        if(entry!=path||(File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
            throw new IOException("草稿描述文件名或文件类型不符");
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        LabFiles.CheckHandle(file);
        if(file.Length is <1 or >4096)throw new InvalidDataException("草稿描述文件大小异常");
        var data=new byte[(int)file.Length];
        file.ReadExactly(data);
        Draft? draft;
        try{draft=JsonSerializer.Deserialize<Draft>(data);}
        catch(JsonException e){throw new InvalidDataException("草稿描述无法解析",e);}
        // Default System.Text.Json encoding, including field order and explicit null parent.
        if(draft==null||!data.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(draft)))
            throw new InvalidDataException("草稿描述字段或编码不符");
        if(!Identifier(draft.id)||draft.parent!=null&&!Identifier(draft.parent))
            throw new InvalidDataException("草稿编号或父稿编号无效");
        if(string.IsNullOrWhiteSpace(draft.title)||draft.title.Length>40||draft.title.Any(char.IsControl))
            throw new InvalidDataException("草稿名须为 1 至 40 个字符且不能含控制字符");
        if(!(draft.track is "B" or "T" or "G"||DeskSeeds.IsSample(draft.track)&&!DeskSeeds.IsCopy(draft.track)))
            throw new InvalidDataException("草稿的起始谱面不在固定模板中");
        if(!Utc(draft.createdUtc))throw new InvalidDataException("草稿创建时间须为 UTC");

        // App launchers may lowercase the incoming path. Check the physical names.
        var release=new DirectoryInfo(LabFiles.RunRoot).Parent?.Parent?.Parent?.Parent;
        var folder=release?.Parent;
        if(folder==null||folder.Parent is not {} shelf||!string.Equals(release?.Name,"Release",StringComparison.OrdinalIgnoreCase)||
            !string.Equals(folder.Name,draft.id,StringComparison.OrdinalIgnoreCase)||
            shelf.EnumerateDirectories(draft.id).SingleOrDefault()?.Name!=draft.id||
            folder.EnumerateDirectories("Release").SingleOrDefault()?.Name!="Release")
            throw new InvalidDataException("草稿编号与 Release 所在目录不匹配");
        LabFiles.CheckHandle(file);
        VerifySeal(draft,data);
        return draft;
    }
}
