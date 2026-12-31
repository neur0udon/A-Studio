using System.Globalization;
namespace AStudio;

// All generations are private to this lab run. No AppData or chart path is accepted.
internal static partial class Preferences
{
    internal sealed record Key(string Action,Chord? Chord);
    internal sealed record Profile(int Version,Variant Brush,int Width,int Divisions,Key[] Keys,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        string? Density=null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        string? SkyX108=null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        string? SkyZ108=null);
    internal sealed record FileData(Profile Profile,string SHA256);
    internal sealed record Problem(int Generation,string Code);
    internal sealed record Loaded(InputRouter Router,Profile Settings,int From,int Latest,
        ImmutableArray<Key> Inactive,ImmutableArray<Problem> Problems,ImmutableDictionary<int,string> Observed,
        ImmutableArray<Chord> Occupied){
        internal bool ReadOnly=>Problems.Any(x=>x.Code is "FUTURE" or "LOCKED" or "CONFLICT");
    }
    static readonly string Root=Path.Combine(LabFiles.RunRoot,"user-settings");
    static string At(int number){
        if(number is <1 or >9999)throw new ArgumentOutOfRangeException(nameof(number));
        return Path.Combine(Root,"profile-"+number.ToString("D4",CultureInfo.InvariantCulture)+".json");
    }
    static byte[] Encode<T>(T value)=>JsonSerializer.SerializeToUtf8Bytes(value,LabFiles.Json);
    static FileData Seal(Profile p)=>new(p,LabFiles.Digest(Encode(p)));
    internal static Profile Capture(InputRouter router,Variant brush,int width,int divisions)=>
        new(1,brush,width,divisions,router.Keys.OrderBy(k=>k.Key,StringComparer.Ordinal).Select(k=>new Key(k.Key,k.Value)).ToArray());

    // Check the complete draft, not the defaults. Hosts can reserve a key
    // that the user has explicitly removed or rebound in the loaded profile.
    internal static InputRouter Prepare(Document doc,Profile p,IEnumerable<Chord>? occupied=null){
        if(p is not {Version:1,Keys:not null,Divisions:>=0 and <=GridDensity.EveryTick} || !GridDensity.HasValidDigits(p.Divisions,p.Density) || p.Keys.Any(k=>k==null) ||
           !p.Keys.Select(k=>k.Action).SequenceEqual(new EditBindings().Snapshot.Keys.Order(StringComparer.Ordinal)))
            throw new InvalidDataException("键位版本、动作集合或节拍细分无效");
        var router=InputRouter.WithBindings(doc,occupied,p.Keys.Select(k=>KeyValuePair.Create(k.Action,k.Chord)));
        router.Configure(p.Brush,p.Width,p.Divisions);
        return router;
    }
    static int[] Generations(int limit){
        if(!Directory.Exists(Root))return [];
        LabFiles.GuardFolder(Root);
        var ids=new List<int>();
        foreach(string path in Directory.EnumerateFileSystemEntries(Root,"profile-*.json")){
            string name=Path.GetFileName(path);
            if(name.Length!=17||!int.TryParse(name.AsSpan(8,4),NumberStyles.None,CultureInfo.InvariantCulture,out int i)||
               i<1||path!=At(i))throw new IOException("设置目录存在非规范版本名");
            if(i<=limit)ids.Add(i);
        }
        return ids.OrderDescending().ToArray();
    }
    static FileStream Pin(string path,bool move=false){
        LabFiles.GuardFile(path);
        var f=new FileStream(path,FileMode.Open,FileAccess.Read,move?FileShare.Read|FileShare.Delete:FileShare.Read);
        try{
            LabFiles.CheckHandle(f);
            if(f.Length>131072)throw new IOException("设置文件超过读取上限");
            return f;
        }catch{f.Dispose();throw;}
    }
    static byte[] Read(FileStream f){
        var bytes=new byte[(int)f.Length];f.ReadExactly(bytes);return bytes;
    }
    // Old version-1 files can lack newly registered actions. Explicit null
    // means unbound. Unknown IDs survive a roundtrip and never reach Bind().
    static (Profile Active,ImmutableArray<Key> Inactive) Decode(Document doc,byte[] bytes){
        using var raw=JsonDocument.Parse(bytes,new(){AllowDuplicateProperties=false,MaxDepth=10});
        if(raw.RootElement.ValueKind==JsonValueKind.Object &&
           raw.RootElement.TryGetProperty("Profile",out var profile)&&profile.ValueKind==JsonValueKind.Object &&
           profile.TryGetProperty("Version",out var version)&&version.ValueKind==JsonValueKind.Number &&
           version.TryGetInt32(out int next)&&next>1)
            throw new ChartEditException("FUTURE","更新版设置只能保留，不能改写");
        var file=JsonSerializer.Deserialize<FileData>(bytes,LabFiles.Json);
        if(file?.Profile is not {Version:1,Keys:not null} p || !bytes.AsSpan().SequenceEqual(Encode(file)))
            throw new InvalidDataException("设置结构不合法");
        if(LabFiles.Digest(Encode(p))!=file.SHA256)throw new ChartEditException("CHECKSUM","设置摘要不匹配");
        var map=new Dictionary<string,Key>(StringComparer.Ordinal);
        foreach(var k in p.Keys)
            if(k==null||string.IsNullOrWhiteSpace(k.Action)||k.Action.Length>128||k.Action.Any(char.IsControl)||!map.TryAdd(k.Action,k))
                throw new InvalidDataException("设置中有重复或无效动作");
        var defaults=Capture(new InputRouter(doc),p.Brush,p.Width,p.Divisions);
        // When loading the previous 16-action profile, keep a user's Q
        // binding. Never silently replace an existing keyboard shortcut.
        var keys=defaults.Keys.Select(k=>map.Remove(k.Action,out var item)?item:
            k.Action.StartsWith("transport.",StringComparison.Ordinal)&&p.Keys.Any(old=>old.Chord==k.Chord)
                ?k with{Chord=null}:k).ToArray();
        return(p with{Keys=keys},[..map.Values]);
    }
    internal static Loaded Open(Document doc,int latest=9999,IEnumerable<Chord>? occupied=null){
        _=At(latest);
        ImmutableArray<Chord> host=occupied==null?[]:[..occupied];
        var ids=Generations(latest);
        int head=ids.FirstOrDefault();
        var issues=ImmutableArray.CreateBuilder<Problem>();
        var observed=ImmutableDictionary.CreateBuilder<int,string>();
        foreach(int n in ids){
            try{
                using var f=Pin(At(n));
                byte[] b=Read(f);
                observed.Add(n,LabFiles.Digest(b));
                var (active,inactive)=Decode(doc,b);
                var candidate=Prepare(doc,active,host);
                return new(candidate,active,n,head,inactive,issues.ToImmutable(),observed.ToImmutable(),host);
            }catch(ChartEditException e){issues.Add(new(n,e.Code));}
            catch(Exception e)when(e is JsonException or InvalidDataException){issues.Add(new(n,"FORMAT"));}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){issues.Add(new(n,"LOCKED"));}
        }
        // Startup must remain possible if the new host owns a default key
        // and no safe backup exists. Leave only those actions unbound in
        // memory and surface a conflict; never persist the fallback.
        var safe=new EditBindings().Snapshot;
        foreach(var pair in safe)
            if(pair.Value is {} key&&host.Contains(key)){
                if(!issues.Any(i=>i.Generation==0))issues.Add(new(0,"CONFLICT"));
                safe=safe.SetItem(pair.Key,null);
            }
        var defaults=InputRouter.WithBindings(doc,host,safe);
        return new(defaults,Capture(defaults,Variant.ExUp,4,0),0,head,[],issues.ToImmutable(),observed.ToImmutable(),host);
    }
    internal static (InputRouter Router,Profile Settings,int From) Restore(Document doc,int latest){
        var selected=Open(doc,latest);
        return(selected.Router,selected.Settings,selected.From);
    }
    internal static void Store(int number,Document doc,Profile p){
        _=At(number);
        var current=Open(doc);
        if(current.Latest+1!=number)throw new IOException("设置版本已存在或不连续");
        _=Apply(doc,current,p);
    }
    // Publish once, then let the caller replace its active router. Older
    // generations, including invalid backups and failed parts, stay untouched.
    internal static Loaded Apply(Document doc,Loaded current,Profile draft,IEnumerable<Chord>? occupied=null)=>
        Publish(doc,current,draft,occupied,null);
    static Loaded Publish(Document doc,Loaded current,Profile draft,IEnumerable<Chord>? occupied,Action? beforeMove){
        if(current.ReadOnly)throw new ChartEditException("LOCKED","版本、文件占用或快捷键冲突未解决，请重新加载");
        string target=At(current.Latest+1);
        if(draft?.Keys==null)throw new InvalidDataException("缺少键位映射");
        var active=draft with{Keys=draft.Keys.ToArray()};
        var host=occupied==null?current.Occupied:occupied.ToImmutableArray();
        var router=Prepare(doc,active,host);
        var data=Seal(active with{Keys=[..active.Keys,..current.Inactive]});
        var expected=Encode(data);
        if(expected.Length>131072)throw new InvalidDataException("设置文件过大");
        Directory.CreateDirectory(Root);
        LabFiles.GuardFolder(Root);
        string pending=Path.Combine(Root,"pending-"+Guid.NewGuid().ToString("N")+".json");
        static IOException Changed()=>new("其他实例已修改设置，请重新加载");
        var pins=new List<FileStream>();
        try{
            foreach(var (number,hash) in current.Observed){
                var f=Pin(At(number));pins.Add(f);
                if(LabFiles.Digest(Read(f))!=hash)throw Changed();
            }
            if(Generations(9999).FirstOrDefault()!=current.Latest)throw Changed();
            LabFiles.Write(pending,data);
            using var staged=Pin(pending,true);
            var bytes=Read(staged);
            if(!bytes.AsSpan().SequenceEqual(expected))throw Changed();
            _=Decode(doc,bytes);
            beforeMove?.Invoke();
            if(Generations(9999).FirstOrDefault()!=current.Latest)throw Changed();
            File.Move(pending,target,false);
            using var confirmed=Pin(target);
            if(!Read(confirmed).AsSpan().SequenceEqual(expected))throw Changed();
            var numberNow=current.Latest+1;
            return new(router,active,numberNow,numberNow,current.Inactive,[],
                ImmutableDictionary<int,string>.Empty.Add(numberNow,LabFiles.Digest(expected)),host);
        }finally{foreach(var f in pins)f.Dispose();}
    }
}
