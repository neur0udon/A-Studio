using System.Globalization;
namespace AStudio;

// The desktop compiles the reviewed A04 preferences in its own assembly.
// Reuse the same schema and file guards without using its fixed test folder.
internal static partial class Preferences
{
    internal static byte[] DeskEncode(Profile settings)=>Encode(Seal(settings));
    internal static (Profile Profile,ImmutableArray<Key> Inactive) DeskDecode(Document d,byte[] raw)=>Decode(d,raw);
    internal static FileStream DeskPin(string name,bool moving=false)=>Pin(name,moving);
    internal static byte[] DeskRead(FileStream f)=>Read(f);
}

// One instance per desktop input queue. No caller can supply a file name.
internal sealed partial class DeskPrefs
{
    static readonly ImmutableArray<Chord> Host=[
        new("S",Ctrl:true),new("S",Ctrl:true,Shift:true),new("F8")];
    // Keep the desktop defaults separate from the shared A04 routing rules.
    // Existing profiles include explicit unbindings and are loaded as saved.
    static readonly Chord MirrorKey813=new("M",Ctrl:true);
    static readonly ImmutableDictionary<string,Chord?> Defaults813=
        new EditBindings().Snapshot.SetItem("selection.mirror",MirrorKey813);
    static InputRouter NewRouter813(Document doc)=>InputRouter.WithBindings(doc,Host,Defaults813);
    readonly string root;
    readonly object gate=new();
    Document? document;
    InputRouter? active;
    Preferences.Loaded? loaded;
    internal int Width=>loaded?.Settings.Width??4;
    internal string? SkyX108=>loaded?.Settings.SkyX108;
    internal string? SkyZ108=>loaded?.Settings.SkyZ108;

    static void ValidateSky108(string? x,string? z){
        if(x!=null)SkyAxis108.Parse(x,16);
        if(z!=null)SkyAxis108.Parse(z,8);
    }
    internal void SaveSky108(InputRouter router,string? x,string? z){
        lock(gate){
            var (_,state)=Current(router);
            if(string.IsNullOrWhiteSpace(x))x=null;
            if(string.IsNullOrWhiteSpace(z))z=null;
            ValidateSky108(x,z);
            if(state.Latest==0&&x==null&&z==null)return;
            Publish(router,state.Settings with{SkyX108=x,SkyZ108=z},retainSky108:false);
        }
    }
    internal int Divisions=>loaded?.Settings.Divisions??4;
    internal Variant Brush=>loaded?.Settings.Brush??Variant.ExUp;
    internal int Generation=>loaded?.From??0;
    internal bool ReadOnly=>loaded?.ReadOnly??false;
    internal string Notice {get;private set;}="";

    internal DeskPrefs(string directory){
        if(string.IsNullOrWhiteSpace(directory)||!Path.IsPathFullyQualified(directory)||
           !string.Equals(Path.GetFullPath(directory),directory,StringComparison.OrdinalIgnoreCase))
            throw new IOException("设置目录必须为本轮实验的本地绝对路径");
        root=Path.TrimEndingDirectorySeparator(directory);
        LabFiles.GuardFolder(root);
    }
    string At(int n){
        if(n is <1 or >999999)throw new IOException("桌面设置版本号超界");
        return Path.Combine(root,"desk-"+n.ToString("D6",CultureInfo.InvariantCulture)+".json");
    }
    int[] Generations(){
        LabFiles.GuardFolder(root);
        var ids=new List<int>();
        foreach(var file in Directory.EnumerateFileSystemEntries(root,"desk-*.json")){
            var name=Path.GetFileName(file);
            if(name.Length!=16||!int.TryParse(name.AsSpan(5,6),NumberStyles.None,CultureInfo.InvariantCulture,out int n)
                ||file!=At(n))throw new IOException("设置目录中有非规范版本名称");
            ids.Add(n);
        }
        return ids.OrderDescending().ToArray();
    }

    internal sealed record Pending(Document Document,Preferences.Loaded State,string Notice);
    internal InputRouter Create(Document doc){
        lock(gate)return Activate(Stage(doc));
    }
    internal Pending Stage(Document doc){
        ArgumentNullException.ThrowIfNull(doc);
        lock(gate){
            var ids=Generations();
            var pins=ImmutableDictionary.CreateBuilder<int,string>();
            var errors=ImmutableArray.CreateBuilder<Preferences.Problem>();
            Preferences.Loaded? next=null;
            foreach(int n in ids){
                try{
                    using var file=Preferences.DeskPin(At(n));
                    byte[] bytes=Preferences.DeskRead(file);
                    pins.Add(n,LabFiles.Digest(bytes));
                    var (settings,extra)=Preferences.DeskDecode(doc,bytes);
                    try{ValidateSky108(settings.SkyX108,settings.SkyZ108);}
                    catch(FormatException ex){throw new InvalidDataException("Air Slide 网格设置无效",ex);}
                    var router=Preferences.Prepare(doc,settings,Host);
                    next=new(router,settings,n,ids[0],extra,errors.ToImmutable(),pins.ToImmutable(),Host);
                    break;
                }catch(ChartEditException ex){errors.Add(new(n,ex.Code));}
                catch(Exception e)when(e is JsonException or InvalidDataException){errors.Add(new(n,"FORMAT"));}
                catch(Exception e)when(e is IOException or UnauthorizedAccessException){errors.Add(new(n,"LOCKED"));}
            }
            if(next==null){
                var router=NewRouter813(doc);
                router.Configure(Variant.ExUp,4,4);
                next=new(router,Preferences.Capture(router,Variant.ExUp,4,4),0,ids.FirstOrDefault(),[],
                    errors.ToImmutable(),pins.ToImmutable(),Host);
            }
            var fallback=next.From==0?"默认设置":$"版本 {next.From}";
            string hint=errors.Count==0?"":$"设置版本 {next.Latest} 无法加载，已使用{fallback}（{errors[0].Code}）"+
                (next.ReadOnly?"。设置暂时只读":"");
            if(!doc.View.NativeLayers&&next.Settings.Brush is Variant.Tap or Variant.AirUC)
                hint+=(hint.Length==0?"":"。")+"此稿不支持当前笔刷，请先选 ExTAP、FLICK 或 DAMAGE。";
            return new(doc,next,hint);
        }
    }
    internal InputRouter Activate(Pending plan){
        lock(gate){
            active?.Context(EditMode.Unfocused);
            document=plan.Document;loaded=plan.State;active=plan.State.Router;Notice=plan.Notice;
            return active;
        }
    }

    static ChartEditException Conflict()=>new("EXTERNAL","其他实例已更改设置，请重新加载");
    (Document Doc,Preferences.Loaded State) Current(InputRouter router){
        if(document==null||loaded==null||!ReferenceEquals(router,active))
            throw new ChartEditException("STALE","请使用当前文档的键位路由");
        if(ReadOnly)throw new ChartEditException("LOCKED","桌面设置暂时只读，请重新加载");
        if(router.Captured||!router.Control.Preview.IsEmpty)
            throw new ChartEditException("PREVIEW","请先完成或取消当前预览");
        return(document,loaded);
    }

    // Commit to an unoccupied name only. Pin every generation consulted during
    // fallback and compare bytes, even if length and modification time match.
    void Publish(InputRouter router,Preferences.Profile profile,bool retainDigits=true,bool retainSky108=true){
        var (doc,state)=Current(router);
        if(retainSky108)profile=profile with{SkyX108=state.Settings.SkyX108,SkyZ108=state.Settings.SkyZ108};
        if(retainDigits&&profile.Divisions==state.Settings.Divisions&&profile.Density==null)
            profile=profile with{Density=state.Settings.Density};
        _=Preferences.Prepare(doc,profile,Host);
        var bytes=Preferences.DeskEncode(profile with{Keys=[..profile.Keys,..state.Inactive]});
        if(bytes.Length>131072)throw new InvalidDataException("设置过大");
        var digest=LabFiles.Digest(bytes);
        var handles=new List<FileStream>();
        try{
            foreach(var pair in state.Observed){
                var file=Preferences.DeskPin(At(pair.Key));
                handles.Add(file);
                if(LabFiles.Digest(Preferences.DeskRead(file))!=pair.Value)throw Conflict();
            }
            if(Generations().FirstOrDefault()!=state.Latest)throw Conflict();
            if(state.From>0&&state.From==state.Latest&&state.Observed[state.From]==digest)return;
            int generation=state.Latest+1;
            var destination=At(generation);
            var pending=Path.Combine(root,$"pending-pref-{Guid.NewGuid():N}.json");
            LabFiles.GuardFile(pending);
            using(var f=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                LabFiles.CheckHandle(f);
                f.Write(bytes);
                f.Flush(true);
            }
            using var stage=Preferences.DeskPin(pending,true);
            var physical=Preferences.DeskRead(stage);
            if(!physical.AsSpan().SequenceEqual(bytes))throw Conflict();
            _=Preferences.DeskDecode(doc,physical);
            if(Generations().FirstOrDefault()!=state.Latest)throw Conflict();
            LabFiles.CheckHandle(stage);
            File.Move(pending,destination,false);
            using var committed=Preferences.DeskPin(destination);
            if(!Preferences.DeskRead(committed).AsSpan().SequenceEqual(bytes))throw Conflict();
            loaded=new(router,profile,generation,generation,state.Inactive,[],
                ImmutableDictionary<int,string>.Empty.Add(generation,digest),Host);
            Notice="";
        }finally{foreach(var file in handles)file.Dispose();}
    }

    // The host owns the current brush. Use the four-argument overload to
    // persist it explicitly; otherwise a width change leaves its choice intact.
    internal void Save(InputRouter router,int width,int divisions){
        lock(gate)Save(router,width,divisions,Brush);
    }
    internal void Save(InputRouter router,int width,int divisions,Variant brush){
        lock(gate){
            _=Current(router);
            var profile=Preferences.Capture(router,brush,width,divisions);
            Publish(router,profile);
            if(divisions!=GridDensity.EveryTick)sessionDigits=null;
            router.Configure(brush,width,divisions);
        }
    }
    internal void Rebind(InputRouter router,string action,Chord? chord,bool replace=false){
        lock(gate){
            var (doc,_)=Current(router);
            if(chord is {} c&&Host.Contains(c))
                throw new ChartEditException("HOST_KEY","此键已用于保存或导出");
            var draft=Preferences.Prepare(doc,Preferences.Capture(router,Brush,Width,Divisions),Host);
            draft.Bind(action,chord,replace);
            Publish(router,Preferences.Capture(draft,Brush,Width,Divisions));
            router.Bind(action,chord,replace);
        }
    }
    internal void Reset(InputRouter router,string action,bool replace=false){
        if(!Defaults813.TryGetValue(action,out var key))
            throw new ChartEditException("ACTION","未注册动作");
        Rebind(router,action,key,replace);
    }
    internal void ResetAll(InputRouter router){
        lock(gate){
            var (doc,_)=Current(router);
            var draft=NewRouter813(doc);
            Publish(router,Preferences.Capture(draft,Brush,Width,Divisions));
            router.Defaults();
            router.Bind("selection.mirror",MirrorKey813);
        }
    }
}
