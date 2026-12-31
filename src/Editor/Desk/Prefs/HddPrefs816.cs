using System.Globalization;
using System.Text;
using System.Text.Json;
using Config=AStudio.HddExport816.Options;

namespace AStudio;

// Machine paths are local preferences only, never part of an .astudio or MGXC.
internal sealed partial class DeskPrefs
{
    sealed record HddRecent(string Tool,string? InstallRoot);
    static string HddFile(string track)=>"hdd-"+LabFiles.Digest(Encoding.UTF8.GetBytes(track))[..20]+".json";
    internal static string HddOption(int id){
        const string symbols="0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        return "A"+symbols[id/1296%36]+symbols[id/36%36]+symbols[id%36];
    }
    internal Config LoadHdd(string track,string name){
        lock(gate){
            T? Load<T>(string file) where T:class {
                string path=Path.Combine(root,file);
                try{
                    LabFiles.GuardFile(path);
                    if(!File.Exists(path))return null;
                    using var f=Preferences.DeskPin(path);
                    if(f.Length is <=0 or >32768)return null;
                    return JsonSerializer.Deserialize<T>(Preferences.DeskRead(f));
                }catch(Exception ex)when(ex is not OutOfMemoryException){return null;}
            }
            var own=Load<Config>(HddFile(track));
            var recent=Load<HddRecent>("hdd-last.json");
            if(own is {Tool:not null,Title:not null,Option:not null,Artist:not null,Designer:not null})
                return own with{Tool=recent?.Tool??own.Tool};
            int id=9000+(track.Length>=6&&int.TryParse(track.AsSpan(2,4),NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,out int seed)?seed%1000:0);
            return new Config(recent?.Tool??"",HddOption(id),id,name,"","",3,14,70,null,recent?.InstallRoot);
        }
    }
    internal void SaveHdd(string track,Config spec){
        lock(gate){
            if(ReadOnly)throw new IOException("设置为只读。");
            // Only paths are shared. Switching sheets must not rewrite global
            // settings just because a title, slot or music ID differs.
            var sheet=JsonSerializer.SerializeToUtf8Bytes(spec);
            var paths=JsonSerializer.SerializeToUtf8Bytes(new HddRecent(spec.Tool,spec.InstallRoot));
            if(sheet.Length>32768||paths.Length>32768)throw new IOException("曲包设置过长。");
            foreach(var (file,payload) in new[]{(HddFile(track),sheet),("hdd-last.json",paths)}){
                var dest=Path.Combine(root,file);
                LabFiles.GuardFile(dest);
                if(File.Exists(dest)){
                    using var current=Preferences.DeskPin(dest);
                    if(current.Length==payload.Length&&Preferences.DeskRead(current).AsSpan().SequenceEqual(payload))continue;
                }
                var temp=Path.Combine(root,$"pending-hdd-{Guid.NewGuid():N}.json");
                LabFiles.GuardFile(temp);
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    LabFiles.CheckHandle(f);f.Write(payload);f.Flush(true);
                }
                using var pinned=Preferences.DeskPin(temp,true);
                if(!Preferences.DeskRead(pinned).AsSpan().SequenceEqual(payload))
                    throw new IOException("曲包设置回读失败。");
                LabFiles.GuardFile(dest);File.Move(temp,dest,true);
            }
        }
    }
}
