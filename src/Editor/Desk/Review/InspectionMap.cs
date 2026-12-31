namespace AStudio;

internal enum InspectionFilter { All, Editable, Protected, Events, Unresolved, SameTick, Overlap }

// No edit handle, physical Item or underlying event is exposed to the caller.
internal sealed record InspectionLine(InspectionAddress Address, string Kind, bool Protected,
    long? Tick, int? Lane, int? Width, long Raw, string Unit, string Value, long? Axis,
    string Reason, int SameTickPeers=0, int OverlapPeers=0, bool ExistingFlickN=false)
{
    internal bool Event=>Address.Event;
    internal int Index=>Address.Index;
    internal string Location=>Address.Location;
    internal bool CanJump=>Tick.HasValue;
}

internal sealed record InspectionStep(InspectionLine Line, int Ordinal, int Total, bool Wrapped);

// InspectionEvent.Tick holds the original event position, not necessarily a tick.
// Use the exact change points of this document's M11.Timing. Do not snap,
// interpolate, apply a preroll, or consult InspectionIndex.EventsAt for BEAT.
internal sealed class InspectionTime
{
    readonly string layout;
    readonly Dictionary<long,M11.Signature> meters=new();
    internal InspectionTime(string layout, ImmutableArray<M11.Signature> signatures){
        this.layout=layout;
        if(signatures.IsDefaultOrEmpty || signatures[0].Bar!=0 || signatures[0].Tick!=0)return;
        long bar=-1;
        double tick=-1;
        foreach(var m in signatures){
            if(m.Bar<=bar || !double.IsFinite(m.Tick) || m.Tick<=tick ||
               m.Top is <1 or >4096 || m.Bottom is <1 or >64){
                meters.Clear();
                return;
            }
            meters.Add(m.Bar,m);
            bar=m.Bar;
            tick=m.Tick;
        }
    }

    internal InspectionLine Project(InspectionAddress address, InspectionEvent e){
        InspectionLine Make(long? tick,string unit,string reason)=>
            new(address,e.Tag,true,tick,null,null,e.Tick,unit,e.Value,e.Axis,reason);
        bool binary=layout=="B", text=layout is "T" or "G" or "V2";
        if(e.Axis==null && (binary && e.Tag=="bpm " || text && e.Tag=="BPM")){
            return e.Tick is >=0 and <=DeskMotion.Limit
                ? Make(e.Tick,"tick","只读速度事件")
                : Make(null,"tick","速度事件超出画布范围");
        }
        if(e.Axis==null && (binary && e.Tag=="beat" || text && e.Tag=="BEAT")){
            if(!meters.TryGetValue(e.Tick,out var m) ||
               e.Value!=FormattableString.Invariant($"{m.Top}/{m.Bottom}"))
                return Make(null,"小节号","拍号与当前时间图无法对应");
            if(m.Tick is <0 or >DeskMotion.Limit || Math.Truncate(m.Tick)!=m.Tick)
                return Make(null,"小节号","拍号位置超出画布范围或不在整数 tick 上");
            return Make((long)m.Tick,"小节号","只读拍号事件");
        }
        return Make(null,"原始位置","事件位置单位未经核定，暂不可跳转");
    }
}

internal sealed class InspectionMap
{
    readonly WeakReference<Document> owner;
    readonly InspectionIndex index;
    readonly ImmutableArray<InspectionLine> objects,events,all;
    readonly Dictionary<InspectionFilter,ImmutableArray<InspectionLine>> filters=new();
    internal RevisionKey Key=>index.Key;
    internal string Layout=>index.Layout;

    internal static InspectionMap Capture(Document doc){
        var map=new InspectionMap(doc,InspectionIndex.Capture(doc));
        map.Expect(doc);
        return map;
    }
    InspectionMap(Document doc,InspectionIndex source){
        owner=new(doc);
        index=source;
        var time=new InspectionTime(Layout,doc.Signatures);
        objects=index.Rows.Select(r=>new InspectionLine(
            new(Key,false,r.Index,r.Location),r.Kind,r.Protected,
            r.PositionValid?r.Tick:null,r.PositionValid?r.X:null,r.Width,
            r.Tick,"tick","",null,!r.PositionValid?"物件位置超出画布范围":
                r.Block??(r.Protected?"无独立引用":r.ExistingFlickN?"存量 FLICK N，仅横移或删除":""),
            r.SameTickPeers,r.OverlapPeers,r.ExistingFlickN)).ToImmutableArray();
        events=index.Events.Select(e=>time.Project(new(Key,true,e.Index,e.Location),e)).ToImmutableArray();
        all=objects.Concat(events).OrderBy(r=>r,Order).ToImmutableArray();
    }

    // Same-tick peers remain distinct. Unresolved rows remain browsable at the end.
    static readonly IComparer<InspectionLine> Order=Comparer<InspectionLine>.Create((a,b)=>{
        int n=(a.Tick??long.MaxValue).CompareTo(b.Tick??long.MaxValue);
        if(n==0)n=a.Event.CompareTo(b.Event);
        if(n==0)n=(a.Lane??16).CompareTo(b.Lane??16);
        return n!=0?n:a.Index.CompareTo(b.Index);
    });
    internal bool IsCurrent(Document doc)=>
        owner.TryGetTarget(out var expected) && ReferenceEquals(expected,doc) && doc.View.Key==Key;
    static ChartEditException Stale()=>new("STALE","文档或修订已改变，请刷新校对清单");
    void Expect(Document doc){
        if(!IsCurrent(doc))throw Stale();
    }
    static bool Matches(InspectionFilter filter,InspectionLine row)=>filter switch {
        InspectionFilter.All=>true,
        InspectionFilter.Editable=>!row.Protected,
        InspectionFilter.Protected=>!row.Event && row.Protected,
        InspectionFilter.Events=>row.Event,
        InspectionFilter.Unresolved=>!row.CanJump,
        InspectionFilter.SameTick=>row.SameTickPeers>0,
        InspectionFilter.Overlap=>row.OverlapPeers>0,
        _=>throw new ArgumentOutOfRangeException(nameof(filter))
    };
    internal ImmutableArray<InspectionLine> Rows(Document doc,InspectionFilter filter=InspectionFilter.All){
        Expect(doc);
        if(filter==InspectionFilter.All)return all;
        ImmutableArray<InspectionLine> result;
        lock(filters){
            if(!filters.TryGetValue(filter,out result)){
                if(!Enum.IsDefined(filter))throw new ArgumentOutOfRangeException(nameof(filter));
                result=all.Where(r=>Matches(filter,r)).ToImmutableArray();
                filters.Add(filter,result);
            }
        }
        Expect(doc);
        return result;
    }
    internal InspectionLine Resolve(Document doc,InspectionAddress address){
        Expect(doc);
        var a=index.Resolve(doc.View.Key,address);
        return (a.Event?events:objects)[a.Index];
    }
    internal InspectionLine ObjectAt(Document doc,RevisionKey key,int physicalIndex){
        Expect(doc);
        if(Key!=key)throw Stale();
        if((uint)physicalIndex>=(uint)objects.Length)
            throw new ChartEditException("INSPECTION","校对物件编号越界");
        return Resolve(doc,objects[physicalIndex].Address);
    }
    internal InspectionLine Target(Document doc,InspectionAddress address){
        var line=Resolve(doc,address);
        return line.CanJump?line:throw new ChartEditException("NO_TICK",line.Reason);
    }
    internal InspectionStep Select(Document doc,InspectionFilter filter,InspectionAddress address){
        var list=Rows(doc,filter);
        var line=Resolve(doc,address);
        int i=list.BinarySearch(line,Order);
        return i<0?throw new ChartEditException("MISS","这条记录不在当前分类中"):
            new(line,i+1,list.Length,false);
    }
    internal InspectionStep Step(Document doc,InspectionFilter filter,Traverse action,
        InspectionAddress? current=null){
        var list=Rows(doc,filter);
        var line=current==null?null:Resolve(doc,current);
        if(list.IsEmpty)throw new ChartEditException("MISS","当前分类没有记录");
        int at=line==null?-1:list.BinarySearch(line,Order);
        int i=action switch {
            Traverse.First=>0,
            Traverse.Last=>list.Length-1,
            Traverse.Next=>line==null?0:at<0?~at:at+1,
            Traverse.Previous=>line==null?list.Length-1:at<0?(~at)-1:at-1,
            _=>throw new ArgumentOutOfRangeException(nameof(action))
        };
        bool wrap=i<0 || i>=list.Length;
        if(wrap)i=i<0?list.Length-1:0;
        Expect(doc);
        return new(list[i],i+1,list.Length,wrap);
    }
}
