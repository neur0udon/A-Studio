using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaneMap = System.Collections.Immutable.ImmutableSortedDictionary<int,AStudio.RowStyleR7>;
namespace AStudio;

internal readonly record struct PenNode(long Tick,int X,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]int Width){
    internal static PenNode Line(long tick,double axis,double z=8,int curve=0){
        if(!double.IsFinite(axis)||Math.Abs(axis)>1024)
            throw new InvalidDataException("X 超出网格范围。");
        axis=Math.Round(axis,6);
        int x=Math.Clamp((int)Math.Floor(axis),0,16);
        return new(tick,x,0){CenterX=x==axis?null:axis,Z=z==8?null:z,Curve=curve};
    }
    // Absent in earlier A Studio projects. Omitting S preserves canonical bytes
    // and therefore the entire history of older paths without a migration.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int Curve{get;init;}
    // No field on legacy points. A guide keeps its geometry without a key.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Guide{get;init;}
    // Section properties belong to the destination vertex. The saved
    // encoding width of an imported AIR axis is never an editing width.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool HideLineR8{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public byte NativeWidthR8{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool NativeStepR8{get;init;}
    // X remains the compatible integral left edge. Custom planes snap the
    // centre of the line, which can be fractional and outside the 16 keys.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? CenterX {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? Z {get;init;}
    internal double HeightZ=>Z??8;
    internal double AxisX=>CenterX??(X+Width*.5);
    internal double LaneX=>Math.Round(AxisX-Width*.5,6);
    internal PenNode WithLaneR6(double left,int width){
        left=Math.Round(left,6);
        if(!double.IsFinite(left)||width is <1 or >16||Math.Abs(left+width*.5)>1024)
            throw new InvalidDataException("中心 X 或键宽超出工程支持的范围。");
        int x=Math.Clamp((int)Math.Floor(left),0,16-width);
        return this with{X=x,Width=width,CenterX=left==x?null:Math.Round(left+width*.5,6)};
    }
    // A bound AIR key widens about the rail, including fractional axes.
    // Keep the compact, integer representation when the left edge is exact.
    internal PenNode ResizeRail81(int width,bool free=false){
        if(width==Width)return this;
        if(width is <1 or >16)throw new InvalidDataException("键宽须为 1 到 16 的整数。");
        double left=Math.Round(AxisX-width*.5,6);
        if(left<0||left+width>16){
            if(free)return AtCenter(AxisX,width);
            throw new InvalidDataException("保持中心时键宽会超出轨道，请减小键宽或先调整中心 X。");
        }
        return WithLaneR6(left,width);
    }
    // An edge dragged by one lane moves its opposite by the same distance.
    internal int RailDragWidth81(int steps,bool free=false){
        int limit=free?16:Math.Clamp((int)Math.Floor(2*Math.Min(AxisX,16-AxisX)+1e-8),Width,16);
        return Math.Clamp(Width+2*steps,2-(Width&1),limit-((limit-Width)&1));
    }
    internal PenNode AtCenter(double c,int width){
        if(width==0)return Line(Tick,c,HeightZ,PenCurve.AirKind(this));
        c=Math.Round(c,6);
        int x=Math.Clamp((int)Math.Floor(c-width*.5),0,16-width);
        return this with{X=x,CenterX=c,Width=width};
    }
}
internal sealed record InkPath(Guid Id,string Pen,bool Ex,PenNode[] Nodes){
    internal bool Sky=>ArrowGlyph.Valid(Pen)||Pen is "line" or "crush" or "airhold";
    // The EX head is the same ExTap that MargreteExchange emits with the
    // ground path. Bare starts, shared seams and guides carry no short key.
    internal bool ExAnchor814=>Ex&&Pen is "hold" or "slide"&&!SharedHead813&&!Nodes[0].Guide;
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long[]? Actions {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool Inverted {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    // Shared EX head effect for Tap, Hold and Slide. Absent means the legacy Up.
    public byte? TapEffectR8 {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool IndependentR8 {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public uint? CrushInterval {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public byte CrushColor {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public byte CrushSpin {get;init;}
    // Parallel to the sorted Action ticks, never to the geometric vertices.
    // Null is the original project encoding. Zero keeps that hit automatic.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public int[]? ActionWidths81{get;init;}
    // Keep automatic contact distinct from a manually disabled single key.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool SharedHead813{get;init;}
    internal long First=>Nodes[0].Tick;
    internal bool HasNode(long tick){
        int lo=0,hi=Nodes.Length;
        while(lo<hi){
            int mid=(lo+hi)/2;
            if(Nodes[mid].Tick<tick)lo=mid+1;
            else hi=mid;
        }
        return lo<Nodes.Length&&Nodes[lo].Tick==tick;
    }
    internal IEnumerable<long> EventTicks(){
        foreach(var n in Nodes)yield return n.Tick;
        if(Actions!=null)foreach(long t in Actions)if(!HasNode(t))yield return t;
    }
    internal long Last=>Nodes[^1].Tick;
    internal void Validate(){
        if(SharedHead813&&(Nodes is not {Length:>=2}||Ex||CrushInterval.HasValue||
            Pen is not ("slide" or "hold" or "airhold" or "line" or "crush")||
            Pen is "slide" or "crush"&&!Nodes[0].Guide))
            throw new InvalidDataException("相接段起点与按键设置不符。");
        if(TapEffectR8 is byte code&&(Pen is not ("tap" or "hold" or "slide")||!Ex||Shape.Lookup(2,code)==null))
            throw new InvalidDataException("背景效果只可用于 EX Tap、EX Hold 或 EX Slide。");
        if(IndependentR8&&!ArrowGlyph.Valid(Pen))throw new InvalidDataException("仅独立箭头支持自由对齐。");
        if(Inverted&&!ArrowGlyph.Valid(Pen))throw new InvalidDataException("只有 AIR 箭头可以反色。");
        if((CrushColor!=0||CrushSpin!=0)&&Pen!="crush"||CrushColor>14&&CrushColor!=35||CrushSpin is not (0 or 4 or 5))
            throw new InvalidDataException("Crush 装饰线颜色或旋转轴无效。");
        if(CrushInterval!=null&&(Pen!="crush"||CrushInterval>int.MaxValue))
            throw new InvalidDataException("Crush 间隔无效。");
        if(Nodes!=null)for(int i=0;i<Nodes.Length;i++){
            var point=Nodes[i];
            if(point.HideLineR8&&Pen!="slide"||point.NativeStepR8&&Pen!="crush"||
                point.NativeWidthR8>16||point.NativeWidthR8!=0&&Pen!="line")
                throw new InvalidDataException("线段的中线、判定或原生轴宽与音符类型不符。");
            if(point.Guide&&(Pen is not ("slide" or "crush")||i==0&&Ex))
                throw new InvalidDataException("此节点不支持关闭按键，或无头 Slide 仍带 EX。");
            if(point.Z is double z&&(Pen is not ("line" or "crush")||!double.IsFinite(z)||Math.Abs(z)>512))
                throw new InvalidDataException("空中节点的 Z 坐标超出范围。");
            if(point.CenterX is double cx&&(!double.IsFinite(cx)||Math.Abs(cx)>1024||
                Pen is not ("line" or "crush")&&cx!=Math.Round(cx,6)||
                point.Width<(Pen=="line"?0:1)||point.Width>16||point.AtCenter(cx,point.Width).X!=point.X))
                throw new InvalidDataException("节点的 X 坐标无效。");
            int curve=Nodes[i].Curve;
            if(!PenCurve.Valid813(Pen,curve)||curve!=0&&i==0)
                throw new InvalidDataException("这段线的缓动类型无效。");
        }
        if(ActionWidths81 is {} widths&&(Pen!="line"||Actions==null||widths.Length!=Actions.Length||
            widths.Any(w=>w is <0 or >16)))
            throw new InvalidDataException("Air Slide 的 Action 键宽与判定点不匹配。");
        if(Actions!=null){
            if(Pen is not ("line" or "airhold")||Nodes is not {Length:>=2})
                throw new InvalidDataException("Action 必须依附在空中长条上。");
            // A segment cut can start with an instantaneous edge whose last
            // vertex already owns an Action. A lone head still cannot own one.
            long prior=Pen=="line"&&Nodes[1].Tick==First?First-1:First;
            foreach(long t in Actions){
                if(t<=prior||t>Last)throw new InvalidDataException("Action 时间须在起点之后、尾端以内，且不可重复。");
                prior=t;
            }
        }
        if(Pen=="tap"){
            if(Id==Guid.Empty||Nodes is not [var key]||key.Tick<0||key.Tick>DeskMotion.Limit||
               key.Width is <1 or >16||key.X<0||key.X>16-key.Width)
                throw new InvalidDataException("Tap 需要一枚轨道范围内的地面键。");
            return;
        }
        if(ArrowGlyph.Valid(Pen)){
            if(Id==Guid.Empty||Ex||Nodes is not [var nArrow]||
               nArrow.Tick<0||nArrow.Tick>DeskMotion.Limit||nArrow.Width is <1 or >16||
               nArrow.X<0||nArrow.X>16-nArrow.Width)
                throw new InvalidDataException("空中箭头需要一个范围内的节点，且不支持 EX。");
            return;
        }
        if(Id==Guid.Empty||Pen is not ("hold" or "slide" or "line" or "crush" or "airhold")||Ex&&Sky||
            Nodes==null||Nodes.Length<(Pen=="crush"?1:2)||(Pen is "hold" or "airhold")&&Nodes.Length!=2)throw new InvalidDataException("无效的线型或起点属性。");
        long previous=-1;
        foreach(var p in Nodes){
            if(p.Tick<0||!CornerR5.Follows(Pen,previous,p.Tick)||p.Tick>DeskMotion.Limit||p.Width<(Pen=="line"?0:1)||p.Width>16||p.X<0||p.X>16-p.Width)
                throw new InvalidDataException(CornerR5.Spatial(Pen)?"节点可以同拍，不能倒序，键宽与轨道须在谱面内。":"节点时间必须递增，键宽与轨道须在谱面内。");
            if((Pen is "hold" or "airhold")&&(p.LaneX!=Nodes[0].LaneX||p.Width!=Nodes[0].Width))
                throw new InvalidDataException("HOLD 两端须同轨同宽。");
            previous=p.Tick;
        }
    }
}

internal sealed partial class Controller {
    internal static Shape MirrorShape81(Shape n)=>n with{X=16-n.X-n.Width,Kind=Flip(n.Kind)};
}

// One immutable operation per file. A trace is associated with a particular
// source and track, never an unstable record number in a patched native file.
// Native steps and project steps share one undo order. Fractions travel with
// their physical row even when the native edit changes its record number.
internal sealed partial class PathBook {
    sealed record Change(InkPath[] Before,InkPath[] After,LaneMap Old,LaneMap Next,bool Physical=false,int Delta=0){
        internal string[]? OldTiming81{get;init;}
        internal string[]? NewTiming81{get;init;}
        // Derived from the existing undo stack during both replay and editing.
        // Snapshots share unchanged branches. A base import has no edit order.
        internal ImmutableDictionary<Guid,int> PathOrder{get;init;}=ImmutableDictionary<Guid,int>.Empty;
        internal ImmutableHashSet<Guid> AutoTails{get;init;}=ImmutableHashSet<Guid>.Empty;
        internal ImmutableList<int>? RowOrder{get;init;}
    }
    internal int LastPathEdit(Guid id)=>edits.TryPeek(out var e)?e.PathOrder.GetValueOrDefault(id):0;
    internal int LastRowEdit(int row)=>edits.TryPeek(out var e)&&e.RowOrder is {} rows&&(uint)row<rows.Count?rows[row]:0;
    Change StampEdit(Change change,OffsetR6[]? offsets,bool anchored){
        edits.TryPeek(out var top);
        int order=edits.Count+(anchored?0:1);
        var byId=top?.PathOrder??ImmutableDictionary<Guid,int>.Empty;
        var autoTails=top?.AutoTails??ImmutableHashSet<Guid>.Empty;
        var byRow=top?.RowOrder;
        if(change.Before.Length>0||change.After.Length>0){
            var next=byId.ToBuilder();
            foreach(var path in change.Before)next.Remove(path.Id);
            foreach(var path in change.After)next[path.Id]=order;
            byId=next.ToImmutable();
            // Reconstruct only the paired edit, never infer automatic tails
            // from an imported chart or a manually unchecked endpoint.
            if(change.Before.Length>0){
                HashSet<SharedCaps813.Site>? starts=null;
                foreach(var p in change.After)
                    if(SharedCaps813.StartsSlide(p)&&!paths.ContainsKey(p.Id))
                        (starts??=[]).Add(SharedCaps813.Key(p,p.Nodes[0]));
                var keep=autoTails;
                foreach(var p in change.Before)autoTails=autoTails.Remove(p.Id);
                foreach(var p in change.After){
                    if(p.Pen!="slide"||!p.Nodes[^1].Guide)continue;
                    if(keep.Contains(p.Id)||starts!=null&&paths.TryGetValue(p.Id,out var prior)&&
                       !prior.Nodes[^1].Guide&&starts.Contains(SharedCaps813.Key(p,p.Nodes[^1])))
                        autoTails=autoTails.Add(p.Id);
                }
            }
        }
        if(offsets is {Length:>0}){
            var next=(byRow??ImmutableList.CreateRange(Enumerable.Repeat(0,physicalCount))).ToBuilder();
            foreach(var offset in offsets)next[offset.Row]=order;
            byRow=next.ToImmutable();
        }
        return change with{PathOrder=byId,RowOrder=byRow,AutoTails=autoTails};
    }
    internal string[]? TimingLines81{get;private set;}
    sealed record Packet(int Version,string Track,string Seed,int Serial,string Prior,int Revision,string Hash,
        string Action,InkPath[] New,Guid[] Removed,string Digest){
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public OffsetR6[]? Lanes{get;init;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public string[]? Timing81{get;init;}
    }
    static string Root=>DeskProgram.Data;
    readonly string track,seed,prefix;
    internal bool EditableRootR8{get;}
    internal bool PrivateSourceR8{get;}
    int latest,lastPacketRevision81;
    string lastHash="";
    readonly Stack<Change> edits=new(),future=new();
    readonly Dictionary<Guid,InkPath> paths=[];
    internal InkPath[] Current{get;private set;}=[];
    internal string? Error{get;private set;}
    internal bool CanUndo=>edits.Count>0;
    internal bool CanRedo=>future.Count>0;
    internal int Serial=>latest;
    internal bool Contains(Guid id)=>paths.ContainsKey(id);
    internal InkPath? FindPath(Guid id)=>paths.GetValueOrDefault(id);
    internal InkPath Saved813(InkPath p)=>paths.GetValueOrDefault(p.Id)??p;
    string FileName(int n)=>Path.Combine(Root,prefix+n.ToString("D8",System.Globalization.CultureInfo.InvariantCulture)+".json");
    static void Require(bool ok){if(!ok)throw new InvalidDataException("线稿历史与当前工程不一致，已保留原文件。");}
    static byte[] Encode(Packet v)=>JsonSerializer.SerializeToUtf8Bytes(v with{
        Digest=LabFiles.Digest(JsonSerializer.SerializeToUtf8Bytes(v with{Digest=""}))});
    void Refresh()=>Current=paths.Values.OrderBy(p=>p.First).ThenBy(p=>p.Id).ToArray();
    static FileStream Pin(string path,bool moving=false){
        LabFiles.GuardFile(path);
        var f=new FileStream(path,FileMode.Open,FileAccess.Read,moving?FileShare.Read|FileShare.Delete:FileShare.Read);
        try{
            LabFiles.CheckHandle(f);
            if(f.Length is <1 or >4194304)throw new InvalidDataException("线稿记录大小异常。");
            return f;
        }catch{f.Dispose();throw;}
    }
    static byte[] Bytes(FileStream f){
        byte[] b=new byte[(int)f.Length];f.ReadExactly(b);return b;
    }
    internal PathBook(DeskSession session):this(session.Track,session.Doc,false){}
    PathBook(string track,Document doc,bool rescueOnly){
        this.track=track;seed=doc.SourceHash;
        if(DeskSeeds.IsCopy(track)&&doc.View.Layout=="B"){
            var tags=MargreteBinary.TagsR8(DeskSeeds.Open(track));
            EditableRootR8=tags.Editable;
            PrivateSourceR8=tags.Editable||tags.Projected;
        }
        prefix="lines-"+LabFiles.Digest(Encoding.UTF8.GetBytes(track+"\n"+seed))[..20]+"-";
        try{
            LabFiles.GuardFolder(Root);
            var all=Directory.GetFileSystemEntries(Root,prefix+"*.json").Order(StringComparer.Ordinal).ToArray();
            // An exact X and its native anchor use two files. A prepared
            // attachment is live only when its matching native revision exists.
            if(File.Exists(PreparedR6))all=[..all,PreparedR6];
            var journal=doc.History();
            physicalCount=InitialCount(doc.View.Items.Length,journal);
            int revision=0,initial=physicalCount;
            MirrorCenters81? centers=null;
            bool CenteredAtRevision(int row)=>(centers??=new(journal,InitialCenters91(journal,doc.View,initial))).Contains(revision,row);
            foreach(string name in all){
                bool prepared=name==PreparedR6;
                Require(prepared||name==FileName(latest+1));
                using var f=Pin(name,prepared);
                var raw=Bytes(f);
                var v=JsonSerializer.Deserialize<Packet>(raw,new JsonSerializerOptions{AllowDuplicateProperties=false,MaxDepth=12})
                    ??throw new InvalidDataException("线稿记录为空。");
                Require(v.Version==1&&v.Track==track&&v.Seed==seed&&v.Serial==latest+1&&
                    v.Prior==lastHash&&raw.AsSpan().SequenceEqual(Encode(v))&&v.Revision>=revision);
                if(prepared){
                    Require(v.Revision>revision&&(v.Action=="attach"&&v.Lanes is {Length:1}||
                        v.Action=="combined"&&v.Lanes==null&&v.New.Length+v.Removed.Length>0||
                        v.Action=="follow"&&FollowPacketR8(v.New,v.Removed,v.Lanes)||
                        v.Timing81==null&&BatchPacket81(v.Action,v.New,v.Removed,v.Lanes)));
                    if(v.Revision==journal.Length+1){
                        if(rescueOnly)break;
                        // The checkpoint never committed. Preserve the abandoned
                        // record without applying it to a future, unrelated edit.
                        var orphan=Path.Combine(Root,"pending-lines-"+Guid.NewGuid().ToString("N")+".part");
                        LabFiles.GuardFile(orphan);File.Move(name,orphan,false);
                        break;
                    }
                }
                Require(v.Revision<=journal.Length&&v.Hash==(v.Revision==0?seed:journal[v.Revision-1].After));
                bool advanced=v.Revision>revision;
                while(revision<v.Revision)Native(journal[revision++]);
                if(Anchored81(v.Action))Require(advanced&&journal[revision-1].Mode=="edit");
                if(v.Action=="combined")Require(journal[revision-1].Changes.All(c=>c.Before!=null&&c.After==null));
                var change=Review(v.Action,v.New,v.Removed,v.Lanes,Anchored81(v.Action)?journal[revision-1]:null,
                    v.Timing81,CenteredAtRevision);
                if(prepared&&!rescueOnly)CommitPreparedR6(FileName(v.Serial));
                Apply(change,v.Action,v.Lanes);
                latest++;lastHash=LabFiles.Digest(raw);lastPacketRevision81=revision;
            }
            while(revision<journal.Length)Native(journal[revision++]);
            Require(doc.View.Items.Length==physicalCount);
            CheckRows(doc.View,LanesR6);
            Refresh();
        }catch(Exception ex)when(ex is not OutOfMemoryException){
            Error="线稿只读 · "+ex.Message;
            Refresh();
        }
    }

    internal bool PathFirst(bool undo){
        var source=undo?edits:future;
        return source.Count!=0&&!source.Peek().Physical;
    }
    static bool Batch81(string action)=>action is "batch-move" or "batch-paste" or "batch-mirror";
    static bool Anchored81(string action)=>action is "attach" or "combined" or "follow"||Batch81(action);
    static bool BatchPacket81(string action,InkPath[] put,Guid[] remove,OffsetR6[]? offsets)=>action switch{
        "batch-move"=>offsets==null?put.Length+remove.Length>0:remove.Length==0&&offsets.Length>0,
        "batch-paste" or "batch-mirror"=>remove.Length==0&&(offsets==null?put.Length>0:offsets.Length>0),
        _=>false
    };
    static bool CenteredAir81(Shape? n)=>n!=null&&n.X*2+n.Width==16;
    // A centred AIR has no native change, but its project direction can flip.
    // Later edits may have moved or deleted that row. Lazily track membership
    // at the packet's own revision, sharing unchanged rows across undo steps.
    // Recover the original anchor flags lazily. Native Flick and Damage can
    // already exist at X=8 in the imported document. A mirror can then change
    // only their signed project displacement, leaving no native row delta.
    static ImmutableList<bool> InitialCenters91(Entry[] journal,Frame latest,int initial){
        var rows=latest.Items.Select(n=>CenteredAir81(n.Reference?.Short)).ToImmutableList();
        var live=new Stack<Entry>();var future=new Stack<Entry>();
        foreach(var entry in journal){
            if(entry.Mode=="undo")future.Push(live.Pop());
            else if(entry.Mode=="redo")live.Push(future.Pop());
            else{live.Push(entry);future.Clear();}
        }
        foreach(var edit in live){
            int added=edit.Changes.Count(c=>c.Before==null);
            if(added>0)rows=rows.RemoveRange(rows.Count-added,added);
            foreach(var c in edit.Changes.Where(c=>c.After==null).OrderBy(c=>c.Index))
                rows=rows.Insert(c.Index,CenteredAir81(c.Before));
            foreach(var c in edit.Changes)
                if(c.Before!=null&&c.After!=null)rows=rows.SetItem(c.Index,CenteredAir81(c.Before));
        }
        Require(rows.Count==initial);
        return rows;
    }
    sealed class MirrorCenters81(Entry[] journal,ImmutableList<bool> origin){
        int revision;
        ImmutableList<bool> rows=origin;
        readonly Stack<ImmutableList<bool>> past=new(),future=new();
        internal bool Contains(int target,int row){
            while(revision<target){
                var entry=journal[revision++];
                if(entry.Mode=="undo"){future.Push(rows);rows=past.Pop();continue;}
                if(entry.Mode=="redo"){past.Push(rows);rows=future.Pop();continue;}
                past.Push(rows);future.Clear();
                foreach(var c in entry.Changes){
                    if(c.Before==null)rows=rows.Add(CenteredAir81(c.After));
                    else if(c.After!=null){
                        bool centered=CenteredAir81(c.After);
                        if(rows[c.Index]!=centered)rows=rows.SetItem(c.Index,centered);
                    }
                }
                foreach(var c in entry.Changes.Where(c=>c.After==null).OrderByDescending(c=>c.Index))
                    rows=rows.RemoveAt(c.Index);
            }
            return rows[row];
        }
    }
    void CheckMirror81(Entry entry,Change step,OffsetR6[]? offsets,LaneMap next,Func<int,bool> centered){
        Require(step.Delta==0);
        var changed=new HashSet<int>();
        foreach(var c in entry.Changes){
            Require((uint)c.Index<physicalCount&&changed.Add(c.Index)&&c.Before!=null&&c.After!=null&&
                c.Before!=c.After&&Controller.MirrorShape81(c.Before)==c.After);
            // Read Old before Project can clear a fraction at the right edge.
            var old=step.Old.GetValueOrDefault(c.Index);
            Require(old.Units%1_000_000==0&&step.Next.GetValueOrDefault(c.Index)==old&&
                ((old with{Units=0})==default||c.Before!.Kind==Variant.AirUC)&&
                next.GetValueOrDefault(c.Index)==(old with{Lean=-old.Lean,Units=-old.Units}));
        }
        if(offsets==null)return;
        foreach(var offset in offsets){
            int row=offset.Row;
            var old=step.Old.GetValueOrDefault(row);
            Require(old.Units%1_000_000==0&&(old.Lean!=0||old.Units!=0)&&step.Next.GetValueOrDefault(row)==old&&
                next.GetValueOrDefault(row)==(old with{Lean=-old.Lean,Units=-old.Units})&&
                (changed.Contains(row)||centered(row)));
        }
    }
    // Check the actual journal entry on both publication and replay. A paste
    // can carry just row styles, so a nonempty path array is not an anchor.
    void CheckBatch81(string action,Entry entry,InkPath[] put,Guid[] remove,OffsetR6[]? offsets,
        LaneMap next,Func<int,bool> centered){
        Require(BatchPacket81(action,put,remove,offsets)&&entry is {Mode:"edit",Changes.Length:>0}&&
            edits.Count>0&&edits.Peek() is {Physical:true,Before.Length:0,After.Length:0});
        var step=edits.Peek();
        if(action=="batch-mirror"){
            CheckMirror81(entry,step,offsets,next,centered);
            return;
        }
        if(action=="batch-move"){
            Require(step.Delta==0);
            var rows=new HashSet<int>();
            (long Tick,int X)? shift=null;
            int? residual=null;
            if(offsets!=null)Require(offsets.Length==entry.Changes.Length);
            foreach(var c in entry.Changes){
                Require((uint)c.Index<physicalCount&&rows.Add(c.Index)&&c.Before!=null&&c.After!=null);
                var before=c.Before!;var after=c.After!;
                var delta=(after.Tick-before.Tick,after.X-before.X);
                shift??=delta;
                Require(delta!=(0,0)&&delta==shift.Value&&(before with{Tick=after.Tick,X=after.X})==after);
                var prior=step.Old.GetValueOrDefault(c.Index);
                var updated=next.GetValueOrDefault(c.Index);
                if(offsets!=null){
                    int deltaUnits=checked(updated.Units-prior.Units);
                    residual??=deltaUnits;
                    Require(deltaUnits!=0&&deltaUnits%1_000_000==0&&deltaUnits==residual&&
                        prior.Units%1_000_000==0&&(prior with{Units=updated.Units})==updated);
                }else Require(updated==prior);
                Require(OffsetFits91(after.X,after.Width,updated.Units));
            }
            return;
        }
        Require(step.Delta==entry.Changes.Length&&step.Delta<=physicalCount&&
            entry.Changes.All(c=>c is {Index:-1,Before:null,After:not null}));
        if(offsets==null)return;
        int first=physicalCount-step.Delta;
        foreach(var offset in offsets){
            // ApplyOffsets has already checked order, range and style values.
            Require(offset.Row>=first);
            var note=entry.Changes[offset.Row-first].After!;
            Require((offset.Lean==0&&!offset.Inverted||note.Kind==Variant.AirUC)&&
                OffsetFits91(note.X,note.Width,offset.Units));
        }
    }
    // A pasted standalone Action needs its original rail. Compare the node
    // values, since deserialization gives even an unchanged rail a new array.
    static void CheckPastedActions81(InkPath before,InkPath after){
        var old=before.Actions??[];
        var hits=after.Actions??[];
        Require(before.Pen is "line" or "airhold"&&hits.Length>old.Length&&
            before.Nodes.AsSpan().SequenceEqual(after.Nodes)&&
            (after with{Nodes=before.Nodes,Actions=before.Actions,ActionWidths81=before.ActionWidths81})==before);
        // Both paths are validated. Their sorted hit lists make this linear.
        int j=0;
        for(int i=0;i<old.Length;i++){
            while(j<hits.Length&&hits[j]<old[i])j++;
            Require(j<hits.Length&&hits[j]==old[i]&&
                (before.ActionWidths81?[i]??0)==(after.ActionWidths81?[j]??0));
            j++;
        }
    }
    Change Review(string action,InkPath[] put,Guid[] remove,OffsetR6[]? offsets,Entry? anchor,string[]? timing,
        Func<int,bool> centered){
        if(timing!=null){
            Require(action is "edit" or "native-base" or "project-base");
            Require(TempoText81.Parse(timing).Lines().SequenceEqual(timing));
        }
        if(action is "undo" or "redo"){
            var from=action=="undo"?edits:future;
            Require(put.Length==0&&remove.Length==0&&offsets==null&&from.Count!=0&&!from.Peek().Physical);
            return from.Peek();
        }
        var next=ApplyOffsets(LanesR6,offsets,physicalCount,true);
        if(action=="follow")return ReviewFollowR8(anchor!,put,remove,offsets,next);
        bool batch=Batch81(action);
        if(batch)CheckBatch81(action,anchor!,put,remove,offsets,next,centered);
        if(action=="attach"){
            Require(put.Length==0&&remove.Length==0&&offsets is {Length:1}&&edits.Count>0&&edits.Peek().Physical);
            return edits.Peek() with{Next=next};
        }
        bool combined=action=="combined";
        if(combined)Require(offsets==null&&edits.Count>0&&edits.Peek() is {Physical:true,Delta:<0,Before.Length:0,After.Length:0});
        bool imported=action=="native-base";
        if(imported)Require(latest==0&&edits.Count==0&&future.Count==0&&paths.Count==0&&
            remove.Length==0&&EditableRootR8);
        bool snapshot=action=="project-base";
        if(snapshot)Require(latest==0&&paths.Count==0&&LanesR6.IsEmpty&&TimingLines81==null&&
            remove.Length==0&&(put.Length!=0||offsets!=null||timing!=null||EditableRootR8));
        Require(imported||snapshot||(action=="edit"||combined||batch)&&(put.Length+remove.Length>0||offsets!=null||timing!=null));
        var seen=new HashSet<Guid>();
        var previous=new List<InkPath>();
        foreach(Guid id in remove){
            Require(seen.Add(id)&&paths.ContainsKey(id));previous.Add(paths[id]);
        }
        foreach(var v in put){
            v.Validate();Require(seen.Add(v.Id));
            if(paths.TryGetValue(v.Id,out var current)){
                if(action=="batch-paste")CheckPastedActions81(current,v);
                previous.Add(current);
            }
        }
        if(combined||batch)return edits.Peek() with{Before=[..previous],After=put,Next=next};
        return new Change([..previous],put,LanesR6,next){OldTiming81=TimingLines81,NewTiming81=timing};
    }
    void Apply(Change change,string action,OffsetR6[]? offsets){
        bool reverse=action=="undo";
        if(change.NewTiming81!=null)TimingLines81=reverse?change.OldTiming81:change.NewTiming81;
        LanesR6=reverse?change.Old:change.Next;
        if(action=="native-base"){ApplyPathsR7(change,false);return;}
        if(action=="project-base"){
            // A v1 project transports the final layer, without the interleaved
            // edit log. Do not unwind native anchors into an unrelated layer.
            // This boundary must apply on disk replay as well as on import.
            edits.Clear();
            future.Clear();
            ApplyPathsR7(change,false);
            return;
        }
        if(Anchored81(action)){
            change=StampEdit(change,offsets,true);
            edits.Pop();edits.Push(change);
        }
        else if(action=="edit"){future.Clear();edits.Push(StampEdit(change,offsets,false));}
        else if(reverse)future.Push(edits.Pop());
        else edits.Push(future.Pop());
        ApplyPathsR7(change,reverse);
    }
    void ApplyPathsR7(Change change,bool reverse){
        foreach(var x in reverse?change.After:change.Before)paths.Remove(x.Id);
        foreach(var x in reverse?change.Before:change.After)paths[x.Id]=x;
    }
    internal void RequireCurrent(){
        if(Error!=null)throw new IOException(Error);
        LabFiles.GuardFolder(Root);
        FinishOffsetR6();
        Require(!File.Exists(PreparedR6)&&!Directory.Exists(PreparedR6));
        if(latest>0){
            using var hold=Pin(FileName(latest));Require(LabFiles.Digest(Bytes(hold))==lastHash);
        }
        Require(!File.Exists(FileName(latest+1))&&!Directory.Exists(FileName(latest+1)));
    }
    internal void Publish(DeskSession session,string action,InkPath[] put,Guid[] remove,OffsetR6[]? offsets=null,Action? saveAnchor=null)=>
        Publish81(session,action,put,remove,offsets,saveAnchor,null);
    // The blank origin is an immutable 120 BPM template. Persist an initial
    // timing layer against the staged document, outside the user's undo stack.
    internal static void InitializeTiming(string id,Document doc,TempoText81 timing){
        Require(doc.View.Key.Revision==0&&doc.View.Items.IsEmpty&&doc.View.Ledger.Track==id);
        var book=new PathBook(id,doc,true);
        book.RequireCurrent();
        Require(book.Serial==0);
        book.PublishDocument(id,doc,"project-base",[],[],null,null,timing.Lines(),true);
    }
    internal void Publish81(DeskSession session,string action,InkPath[] put,Guid[] remove,OffsetR6[]? offsets,Action? saveAnchor,string[]? timing,bool restoring=false)=>
        PublishDocument(session.Track,session.Doc,action,put,remove,offsets,saveAnchor,timing,restoring);
    void PublishDocument(string id,Document doc,string action,InkPath[] put,Guid[] remove,OffsetR6[]? offsets,Action? saveAnchor,string[]? timing,bool restoring){
        Require(Anchored81(action)==(saveAnchor!=null));
        Require(id==track&&doc.SourceHash==seed&&latest<99999999);
        var frame=doc.View;
        var view=frame.Key;
        if(Batch81(action))Require(view.Revision>lastPacketRevision81&&frame.Items.Length==physicalCount);
        var anchor=action=="follow"||Batch81(action)?doc.LastEntryR6:null;
        // A migration carries the author’s exact head choices, even on a legacy seam.
        if(!restoring&&(action is "edit" or "combined"||Batch81(action)))
            put=SharedCaps813.Plan(paths,put,remove,action=="batch-paste",edits.TryPeek(out var last)?last.AutoTails:null);
        var change=Review(action,put,remove,offsets,anchor,timing,
            row=>CenteredAir81(frame.Items[row].Reference?.Short));
        int number=latest+1;
        var op=new Packet(1,track,seed,number,lastHash,view.Revision,view.Hash,action,put,remove,""){Lanes=offsets,Timing81=timing};
        var bytes=Encode(op);
        if(bytes.Length>4194304)throw new InvalidDataException("线稿操作过大，请分段编辑。");
        RequireCurrent();
        string name=saveAnchor==null?FileName(number):PreparedR6;
        string pending=Path.Combine(Root,"pending-lines-"+Guid.NewGuid().ToString("N")+".part");
        LabFiles.GuardFile(pending);
        using(var f=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            LabFiles.CheckHandle(f);f.Write(bytes);f.Flush(true);
        }
        using var stage=Pin(pending,true);
        Require(Bytes(stage).AsSpan().SequenceEqual(bytes));
        RequireCurrent();
        LabFiles.GuardFile(name);
        File.Move(pending,name,false);
        Apply(change,action,offsets);
        latest=number;lastHash=LabFiles.Digest(bytes);lastPacketRevision81=view.Revision;
        flushAnchorR6=saveAnchor;
        Refresh();
        FinishOffsetR6();
    }
    internal sealed record Layer(string SHA,string Chart,int Count);
    sealed record Bundle(int version,string format,string track,string origin,string chart,InkPath[] paths,int formalCells,string digest){
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public OffsetR6[]? lanes{get;init;}
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public string[]? Timing81{get;init;}
        // Distinguish an intentional deletion of the entire editable layer
        // from an incomplete backup in which its sidecar went missing.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public bool emptiedR8{get;init;}
    }
    internal const int Capacity=4194304;
    static byte[] Seal(Bundle doc){
        var unsigned=JsonSerializer.SerializeToUtf8Bytes(doc with{digest=""});
        return JsonSerializer.SerializeToUtf8Bytes(doc with{digest=LabFiles.Digest(unsigned)});
    }
    internal byte[]? Export(DeskSession session){
        RequireCurrent();
        Require(session.Track==track&&session.Doc.SourceHash==seed);
        return PackLayer813(session.Doc.View);
    }
    // Never finish a failing save or move a prepared attachment during rescue.
    // Prefer the committed in-memory geometry, including any paired pending edit.
    internal static byte[]? RescueLayer813(string track,Document doc,Frame frame,PathBook? active){
        var source=active!=null&&active.track==track&&active.seed==doc.SourceHash&&active.Error==null?
            active:new PathBook(track,doc,true);
        if(source.Error!=null)throw new InvalidDataException(source.Error);
        Require(ReferenceEquals(doc.View,frame)&&frame.Items.Length==source.physicalCount);
        var bytes=source.PackLayer813(frame);
        if(bytes!=null)Inspect(bytes,frame.Key.Hash);
        return bytes;
    }
    byte[]? PackLayer813(Frame frame){
        bool empty=Current.Length==0&&LanesR6.IsEmpty&&TimingLines81==null;
        if(empty&&!EditableRootR8)return null;
        CheckRows(frame,LanesR6);
        var blob=Seal(new(1,"AStudio.paths",track,seed,frame.Key.Hash,Current,0,""){
            Timing81=TimingLines81,emptiedR8=empty,
            lanes=LanesR6.IsEmpty?null:LanesR6.Select(pair=>new OffsetR6(pair.Key,pair.Value.Units){
                Lean=pair.Value.Lean,Inverted=pair.Value.Inverted
            }).ToArray()
        });
        if(blob.Length>Capacity-2048)throw new InvalidDataException("线稿副本超过单文件容量，已保留完整工程。");
        return blob;
    }
    static Bundle Decode(byte[] bytes,string chart){
        var b=JsonSerializer.Deserialize<Bundle>(bytes,new JsonSerializerOptions{AllowDuplicateProperties=false,MaxDepth=12});
        if(b==null||b.version!=1||b.format!="AStudio.paths"||b.formalCells!=0||b.chart!=chart||
           b.origin is not {Length:64}||string.IsNullOrEmpty(b.track)||b.paths==null||b.emptiedR8!=(b.paths.Length==0&&b.lanes==null&&b.Timing81==null)||
           b.paths.Any(p=>p==null||p.Nodes==null)||b.paths.Select(p=>p.Id).Distinct().Count()!=b.paths.Length)
            throw new InvalidDataException("工程线稿与谱面不匹配。请核对同名 .paths.json。");
        foreach(var path in b.paths)path.Validate();
        if(b.Timing81 is {} timing)Require(TempoText81.Parse(timing).Lines().SequenceEqual(timing));
        if(!bytes.AsSpan().SequenceEqual(Seal(b)))throw new InvalidDataException("同名线稿的校验未通过，文件可能不完整。");
        ApplyOffsets(LaneMap.Empty,b.lanes,int.MaxValue,false);
        return b;
    }
    internal static Layer Inspect(byte[] bytes,string chart){
        var doc=Decode(bytes,chart);
        return new(LabFiles.Digest(bytes),chart,doc.paths.Length+(doc.lanes?.Length??0)+(doc.Timing81?.Length??0));
    }
    internal static Layer InspectProject(byte[] bytes,DeskSeeds.SourcePlan plan,Frame frame){
        var doc=Decode(bytes,frame.Key.Hash);
        Require(doc.track==plan.Id&&doc.origin==plan.Hash);
        CheckRows(frame,ApplyOffsets(LaneMap.Empty,doc.lanes,frame.Items.Length,false));
        return new(LabFiles.Digest(bytes),frame.Key.Hash,doc.paths.Length+(doc.lanes?.Length??0)+(doc.Timing81?.Length??0));
    }
    // Reject a conflicting layer before registering a new native revision or
    // switching windows. Read-only replay must never commit a pending edit.
    internal static void CheckProjectTarget816(string id,Document candidate,Layer? layer){
        var local=new PathBook(id,candidate,true);
        if(local.Error!=null)throw new InvalidDataException(local.Error);
        if(local.Serial==0)return;
        var bytes=local.PackLayer813(candidate.View);
        if((bytes==null?null:LabFiles.Digest(bytes))!=layer?.SHA)
            throw new InvalidDataException("本地线稿与工程不同，已保留原稿。请在独立工作台中打开此工程。");
    }
    internal bool Restore(DeskSession session,Layer hint,byte[] packed)=>RestoreLayer(session,hint,packed,false);
    internal bool RestoreLayer(DeskSession session,Layer hint,byte[] packed,bool asProject){
        RequireCurrent();
        if(session.Doc.View.Key.Hash!=hint.Chart||LabFiles.Digest(packed)!=hint.SHA)
            throw new InvalidDataException("副本和当前修订不同，未载入配套线稿。");
        var contents=Decode(packed,hint.Chart);
        if(asProject)Require(contents.track==track&&contents.origin==seed);
        var paths=contents.paths;
        var lanes=ApplyOffsets(LaneMap.Empty,contents.lanes,physicalCount,false);
        CheckRows(session.Doc.View,lanes);
        if(latest>0){
            var equal=JsonSerializer.SerializeToUtf8Bytes(Current).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(paths));
            if(!equal||!lanes.SequenceEqual(LanesR6)||!(contents.Timing81??[]).SequenceEqual(TimingLines81??[]))throw new InvalidDataException("本地已有线稿历史，已保留本地版本，未叠加副本。");
            return false;
        }
        // An initial conversion is the contents of this revision-zero chart.
        // Undo must not remove all extracted notes from the stripped base.
        if(contents.emptiedR8){
            Require(EditableRootR8);
            if(!asProject&&session.Doc.View.Key.Revision!=0)return false;
        }
        bool initial=session.Doc.View.Key.Revision==0&&EditableRootR8;
        Publish81(session,asProject?"project-base":initial?"native-base":"edit",paths,[],contents.lanes,null,contents.Timing81,restoring:true);
        return true;
    }
}
