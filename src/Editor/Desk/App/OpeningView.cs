using System.Text.Json;
namespace AStudio;

// A packaged exercise may set its opening viewport. It cannot select a
// chart, issue a command, restore an old revision, or specify a path.
internal static class OpeningView
{
    sealed record Cue(string Hash,double Origin,double Range);
    internal static (double,double) Read(string track,Frame frame,(double,double) fallback){
        if(track is not ("B" or "T" or "G"))return fallback;
        try{
            string file=Path.Combine(DeskProgram.Data,"opening-view.json");
            if(!File.Exists(file))return fallback;
            LabFiles.GuardFile(file);
            if((File.GetAttributes(file)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)return fallback;
            using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
            LabFiles.CheckHandle(stream);
            if(stream.Length is <1 or >2048)return fallback;
            var raw=new byte[(int)stream.Length];stream.ReadExactly(raw);
            var map=JsonSerializer.Deserialize<Dictionary<string,Cue>>(raw);
            if(map==null||map.Count>3||!map.TryGetValue(track,out var cue)||cue==null||
               cue.Hash!=frame.Key.Hash||!double.IsFinite(cue.Origin+cue.Range)||cue.Origin<0||
               cue.Range is <1 or >15360||cue.Origin+cue.Range>DeskMotion.Limit)return fallback;
            return (cue.Origin,cue.Range);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or
            JsonException or ArgumentException or InvalidOperationException){return fallback;}
    }
}
