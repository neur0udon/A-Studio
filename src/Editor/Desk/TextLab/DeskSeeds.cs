using System.Text;
namespace AStudio;

// The sample id selects one immutable origin. Layout remains B, T or G and
// is never inferred from the export filename or an untrusted path.
internal static partial class DeskSeeds
{
    sealed record Sample(string Id,string Hash,string Payload);
    internal static IEnumerable<string> Names=>Samples.Select(x=>x.Id);
    static Sample? Find(string id)=>Samples.FirstOrDefault(x=>x.Id==id);
    internal static bool IsSample(string id)=>Find(id)!=null||IsCopy(id);
    internal static string Pin(string id)=>IsCopy(id)?Registered(id).Plan.Hash:Find(id)?.Hash??LabFiles.SeedHash(id);
    internal static string Label(string id){
        if(IsCopy(id))return DisplayCopy(id);
        var kind=id[^1] switch{'E'=>"ExTAP U",'F'=>"FLICK N",_=>"DAMAGE"};
        return $"{id}   ·   {kind}";
    }
    internal static string Hint(string id)=>IsCopy(id)?FormatOf(id)+" · 已保存起始副本和独立历史":id[..3] switch{
        "T11"=>"T 十一列 · 第 11 列为 1 的物件只读",
        "T10"=>"T 十一列 · 第 10 列为 1 的物件只读",
        "G10"=>"G 十列 · 第 10 列为 1 的物件只读",
        _=>"零值对照 · 保持原列数"
    };
    internal static byte[] Open(string id){
        if(IsCopy(id))return Registered(id).Source.ToArray();
        if(Find(id) is not {} s)return LabFiles.Source(id);
        var raw=Convert.FromBase64String(s.Payload);
        if(LabFiles.Digest(raw)!=s.Hash)throw new InvalidDataException("样本来源校验失败");
        return raw;
    }
    internal static bool Allows(string track,string layout,string hash){
        if(IsCopy(track))return track[..1]==layout&&Registered(track).Plan.Hash==hash;
        if(Find(track) is {} sample)return track[..1]==layout&&sample.Hash==hash;
        return hash==LabFiles.SeedHash(layout);
    }
    internal static string Resolve(string layout,string hash){
        if(layout is "B" or "T" or "G"){
            var id=TrackOf(layout,hash);
            if(IsCopy(id))return id;
            if(LabFiles.SeedHash(layout)==hash)return layout;
            foreach(var entry in Samples)
                if(entry.Id[..1]==layout&&entry.Hash==hash)return entry.Id;
        }
        throw new ChartEditException("EXPORT","缺少可验证的隔离来源");
    }

    // A recognized nonzero option never supplies defaults for an insertion.
    // A separate, surviving editable short note must supply the layout.
    internal static bool KnownTail(IReadOnlyList<string> fields)=>
        fields.Count==11&&fields[10]=="1"&&fields[9]=="0"&&fields[8]=="0"&&
        fields[7]=="8"&&fields[6]=="4"&&fields[5]=="2"&&fields[4]=="14400"&&
        fields[3]=="N"&&fields[1]=="N"&&(fields[0],fields[2]) is ("e","U") or ("f","N") or ("d","N");

    static readonly UTF8Encoding Exact=new(false,true);
    static IEnumerable<string> FixedParts(byte[] bytes,string layout){
        var text=Exact.GetString(bytes);
        const string notes="BEGIN\tNOTES\n";
        int start=text.IndexOf(notes,StringComparison.Ordinal);
        if(!text.StartsWith("MGCF0\nVERSION\t2\n",StringComparison.Ordinal)||start<0||
           text.Contains('\r')||!text.EndsWith('\n'))throw new InvalidDataException("文本头或换行已改变");
        start+=notes.Length;
        yield return text[..start];
        int width=layout=="T"?11:10;
        while(start<text.Length){
            var end=text.IndexOf('\n',start);
            var line=text[start..end];
            start=end+1;
            if(line.Length>=2&&line[1]=='\t'&&line[0] is 'e' or 'f' or 'd'){
                var f=line.Split('\t');
                if(f.Length!=width)throw new InvalidDataException("独立短键列数已改变");
                if(f[1]=="N"&&f[3]=="N"&&f[2]!="OI"&&f[7]=="8"&&f[8]=="0"&&f[9]=="0"&&
                   (width==10||f[10]=="0"))continue;
            }
            yield return line;
        }
    }
    internal static void Verify(string track,byte[] candidate){
        if(IsCopy(track)){
            var registered=Registered(track);
            VerifySourceRows(registered.Plan,registered.Source,candidate);
            return;
        }
        if(Find(track)==null)return;
        var layout=track[..1];
        if(!FixedParts(Open(track),layout).SequenceEqual(FixedParts(candidate,layout),StringComparer.Ordinal))
            throw new InvalidDataException("原始文本、受保护物件或非零尾列发生变化，已阻止保存");
    }
}
