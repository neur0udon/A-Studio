using System.Globalization;

namespace AStudio;

// One instance per window. This is a view preference, independent of the
// active document, keymap, chart history, brush and snap resolution.
internal sealed class DeskDivider
{
    internal int M {get;private set;}=8;
    internal string Notice {get;private set;}="";

    const string Prefix="divider-";
    static string Root=>DeskProgram.Data;
    static string At(int n)=>Path.Combine(Root,Prefix+n.ToString("D6",CultureInfo.InvariantCulture)+".json");
    static bool Valid(int m)=>m is 2 or 4 or 8 or 16 or 32;
    sealed record Entry(int Version,int Generation,int M,bool ExactLines,string SHA256);
    readonly List<(int Generation,string Hash)> observed=[];
    bool blocked;
    int latest;

    static bool FileError(Exception e)=>e is IOException or UnauthorizedAccessException or
        InvalidDataException or System.Security.SecurityException or NotSupportedException or ArgumentException;
    // Keep the v1 wire format. Both legacy settings now mean M equal divisions.
    static byte[] Encode(int n,int m)=>Seal(new Entry(1,n,m,false,""));
    static byte[] Seal(Entry source){
        var value=source with{SHA256=""};
        string hash=LabFiles.Digest(JsonSerializer.SerializeToUtf8Bytes(value));
        return JsonSerializer.SerializeToUtf8Bytes(value with{SHA256=hash});
    }
    static IEnumerable<int> Versions(){
        LabFiles.GuardFolder(Root);
        foreach(string path in Directory.EnumerateFileSystemEntries(Root,Prefix+"??????.json")){
            var name=Path.GetFileName(path);
            if(name.Length==Prefix.Length+11&&
               int.TryParse(name.AsSpan(Prefix.Length,6),NumberStyles.None,CultureInfo.InvariantCulture,out int n)
               &&n>0&&path==At(n))yield return n;
        }
    }

    // A cold open never writes, even when the newest preference is corrupt.
    // A readable bad generation can be superseded, but an inaccessible file
    // or a future schema is preserved without publishing over its state.
    internal DeskDivider(){
        try{
            foreach(int n in Versions().OrderDescending()){
                if(latest==0)latest=n;
                try{
                    using var f=Preferences.DeskPin(At(n));
                    var raw=Preferences.DeskRead(f);
                    observed.Add((n,LabFiles.Digest(raw)));
                    if(raw.Length>512)continue;
                    var v=JsonSerializer.Deserialize<Entry>(raw);
                    if(v is {Version:>1})blocked=true;
                    if(v is not {Version:1}||v.Generation!=n||!Valid(v.M)||
                       !raw.AsSpan().SequenceEqual(Seal(v)))continue;
                    M=v.M;
                    if(n!=latest)Notice="分割线设置读取异常，沿用上次有效设置。";
                    return;
                }catch(JsonException){ /* Leave malformed data untouched. */ }
                catch(Exception e)when(FileError(e)){blocked=true;}
            }
        }catch(Exception e)when(FileError(e)){blocked=true;}
        if(blocked||latest!=0)Notice="分割线设置无法读取，使用默认 8 等分。";
    }

    // A valid change is usable immediately, including when the disk is full.
    // Return false and surface Notice if the change cannot be persisted.
    internal bool TrySave(int m){
        if(!Valid(m)){
            Notice="分割线仅支持 2、4、8、16 或 32。";
            return false;
        }
        M=m;
        var pins=new List<FileStream>();
        try{
            if(blocked||Versions().DefaultIfEmpty(0).Max()!=latest)return Unavailable();
            foreach(var item in observed){
                var file=Preferences.DeskPin(At(item.Generation));
                pins.Add(file);
                if(LabFiles.Digest(Preferences.DeskRead(file))!=item.Hash)return Unavailable();
            }
            if((latest==0&&m==8)||
               (observed.Count==1&&observed[0].Hash==LabFiles.Digest(Encode(latest,m)))){
                Notice="";return true;
            }
            if(latest>=999999)return Unavailable();
            int next=latest+1;
            var bytes=Encode(next,m);
            var dest=At(next);
            string pending=Path.Combine(Root,$"pending-divider-{Guid.NewGuid():N}.json");
            LabFiles.GuardFile(pending);
            using(var writer=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                LabFiles.CheckHandle(writer);
                writer.Write(bytes);writer.Flush(true);
            }
            using var stage=Preferences.DeskPin(pending,true);
            if(!Preferences.DeskRead(stage).AsSpan().SequenceEqual(bytes)||
               Versions().DefaultIfEmpty(0).Max()!=latest)return Unavailable();
            LabFiles.GuardFile(dest);LabFiles.CheckHandle(stage);
            File.Move(pending,dest,false);
            using var result=Preferences.DeskPin(dest);
            if(!Preferences.DeskRead(result).AsSpan().SequenceEqual(bytes))return Unavailable();
            latest=next;
            observed.Clear();observed.Add((next,LabFiles.Digest(bytes)));
            Notice="";return true;
        }catch(Exception e)when(FileError(e)){return Unavailable();}
        finally{foreach(var f in pins)f.Dispose();}
    }
    bool Unavailable(){
        Notice="分割线设置未能保存，本次窗口仍可使用。请检查目录占用或重开后重试。";
        return false;
    }
}
