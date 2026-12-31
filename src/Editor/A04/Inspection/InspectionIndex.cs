namespace AStudio;

// A navigation token has no edit reference. Even byte-identical revisions and
// records from another session require a fresh selection from the current index.
internal sealed record InspectionAddress(RevisionKey Key,bool Event,int Index,string Location);
internal sealed record InspectionEvent(int Index,string Tag,long Tick,long? Axis,string Value,string Location);
internal sealed record InspectionRow(int Index,long Tick,int X,int Width,string Kind,string Location,
    string? Block,bool Protected,bool ExistingFlickN,bool PositionValid,int SameTickPeers,int OverlapPeers);
internal sealed record CoincidentRows(long Tick,ImmutableArray<int> Records,long Pairs,long OverlapPairs);

internal sealed class InspectionIndex
{
    readonly Dictionary<string,InspectionAddress> byLocation=new(StringComparer.Ordinal);
    readonly Dictionary<long,ImmutableArray<int>> byTick;
    readonly Dictionary<long,ImmutableArray<int>> eventsByTick;
    readonly WeakReference<Document>? owner;
    internal RevisionKey Key {get;}
    internal string Layout {get;}
    internal ImmutableArray<InspectionRow> Rows {get;}
    internal ImmutableArray<InspectionEvent> Events {get;}
    internal ImmutableArray<CoincidentRows> Coincidences {get;}

    internal static InspectionIndex Capture(Document doc){
        var view=doc.View;
        // LinkedEvents rechecks the same key while holding the document lock.
        return new(view,doc.LinkedEvents(view.Key),doc);
    }

    internal InspectionIndex(Frame view,ImmutableArray<InspectionEvent> events,Document? doc=null){
        if(doc!=null)owner=new(doc);
        Key=view.Key;Layout=view.Layout;Events=events;
        if(view.Items.IsDefault||events.IsDefault)throw Invalid("缺少记录清单");
        var rows=new InspectionRow[view.Items.Length];
        for(int i=0;i<view.Items.Length;i++){
            var n=view.Items[i];
            if(n.Index!=i)throw Invalid("物理记录序号不连续");
            Bind(false,i,n.Location);
            var r=n.Reference;
            if(r!=null&&(r.Document!=Key.Document||r.Revision!=Key.Revision||r.Before!=Key.Hash||r.Index!=i||
               r.Short.Tick!=n.Tick||r.Short.X!=n.X||r.Short.Width!=n.Width||r.Short.Kind.ToString()!=n.Kind||n.Block!=null))
                throw Invalid("物件来源与当前修订不符");
            bool valid=n.Tick is >=0 and <=1_000_000_000 && n.X is >=0 and <16 && n.Width>0 && n.Width<=16-n.X;
            rows[i]=new(i,n.Tick,n.X,n.Width,n.Kind,n.Location,n.Block,r==null,
                r?.Short.Kind==Variant.Flick,valid,0,0);
        }
        for(int i=0;i<events.Length;i++){
            if(events[i].Index!=i)throw Invalid("事件序号不连续");
            Bind(true,i,events[i].Location);
        }

        byTick=rows.GroupBy(n=>n.Tick).ToDictionary(g=>g.Key,g=>g.Select(n=>n.Index).ToImmutableArray());
        eventsByTick=events.GroupBy(e=>e.Tick).ToDictionary(g=>g.Key,g=>g.Select(e=>e.Index).ToImmutableArray());
        var groups=ImmutableArray.CreateBuilder<CoincidentRows>();
        int[] starts=new int[17],ends=new int[17];
        foreach(var (tick,indices) in byTick.Where(g=>g.Value.Length>1).OrderBy(g=>g.Key)){
            // Only compare physical footprints at the same tick. [X,X+Width)
            // keeps adjacent intervals disjoint. Two prefix tables avoid listing
            // quadratically many pairs for charts with dense shared ticks.
            Array.Clear(starts);Array.Clear(ends);
            foreach(int i in indices){
                var r=rows[i];
                if(!r.PositionValid)continue;
                starts[r.X]++;ends[r.X+r.Width]++;
            }
            for(int i=1;i<=16;i++){
                starts[i]+=starts[i-1];
                ends[i]+=ends[i-1];
            }
            long twice=0;
            foreach(int i in indices){
                var r=rows[i];
                int peers=r.PositionValid?starts[r.X+r.Width-1]-ends[r.X]-1:0;
                twice+=peers;
                rows[i]=r with{SameTickPeers=indices.Length-1,OverlapPeers=peers};
            }
            groups.Add(new(tick,indices,(long)indices.Length*(indices.Length-1)/2,twice/2));
        }
        Rows=[..rows];Coincidences=groups.ToImmutable();
    }

    static ChartEditException Invalid(string reason)=>new("INSPECTION",reason);
    void Bind(bool ev,int id,string source){
        if(string.IsNullOrWhiteSpace(source)||!byLocation.TryAdd(source,new(Key,ev,id,source)))
            throw Invalid("物理位置缺失或重复");
    }
    void Expect(RevisionKey key){
        // A queued UI callback may carry both the old key and the old index.
        // Check the live owner too, without keeping a retired document alive.
        if(key!=Key||owner!=null&&(!owner.TryGetTarget(out var doc)||doc.View.Key!=Key))
            throw new ChartEditException("STALE","校对清单已过期，请在当前修订重新定位");
    }
    internal InspectionAddress Locate(RevisionKey current,string source){
        Expect(current);
        return byLocation.TryGetValue(source,out var a)?a:throw Invalid("找不到原始位置");
    }
    internal InspectionAddress Resolve(RevisionKey current,InspectionAddress address){
        Expect(current);Expect(address.Key);
        var result=Locate(current,address.Location);
        return result==address?result:throw Invalid("索引与来源不匹配");
    }
    internal ImmutableArray<int> At(RevisionKey current,long tick,int? lane=null){
        Expect(current);
        if(lane is <0 or >=16)throw Invalid("轨道越界");
        if(!byTick.TryGetValue(tick,out var ids))return [];
        if(lane is not int x)return ids;
        return ids.Where(i=>Rows[i].PositionValid&&Rows[i].X<=x&&x<Rows[i].X+Rows[i].Width).ToImmutableArray();
    }
    internal ImmutableArray<int> EventsAt(RevisionKey current,long tick){
        Expect(current);
        return eventsByTick.TryGetValue(tick,out var ids)?ids:[];
    }
    internal object Report()=>new{
        layout=Layout,revision=Key.Revision,hash=Key.Hash,rows=Rows,records=Rows.Length,
        protectedRecords=Rows.Count(r=>r.Protected),existingFlickN=Rows.Count(r=>r.ExistingFlickN),
        blockReasons=Rows.Where(r=>r.Protected).GroupBy(r=>r.Block??"无独立引用")
            .ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal),
        invalidPositions=Rows.Where(r=>!r.PositionValid).Select(r=>r.Index).ToArray(),
        sharedTickGroups=Coincidences.Length,sameTickPairs=Coincidences.Sum(g=>g.Pairs),
        overlapPairs=Coincidences.Sum(g=>g.OverlapPairs),groups=Coincidences,
        eventSource=Layout=="B"?"evnt":"HEADER",protectedEvents=Events.Length,events=Events
    };
}
