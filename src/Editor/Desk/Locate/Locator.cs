using System.Globalization;
namespace AStudio;

internal enum LocateKind { Any,Editable,Chord,Mixed,Flick,Extra,Damage,Protected,Tap,AirUC }
internal enum Traverse { Previous,Next,First,Last }
internal readonly record struct Located(long Tick,int? Lane){
    static bool Digits(ReadOnlySpan<char> s,int limit,out long value){
        value=0;
        if(s.Length==0||s.Length>limit)return false;
        foreach(char c in s)if(c is <'0' or >'9')return false;
        return long.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out value);
    }
    internal static Located Parse(string? text,long? from){
        var s=(text??"").AsSpan().Trim();
        int at=s.IndexOf('@');int? lane=null;
        if(at>=0){
            if(!Digits(s[(at+1)..],2,out var n)||n>15)throw new ChartEditException("LANE","@ 后需要 0 到 15 的轨道编号");
            lane=(int)n;s=s[..at];
        }
        bool relative=s.Length>0&&s[0] is '+' or '-';
        bool earlier=relative&&s[0]=='-';
        if(relative)s=s[1..];
        if(!Digits(s,10,out var tick))throw new ChartEditException("TICK","请输入 tick，例如 19200、+120 或 24000@04");
        if(relative){
            if(from is not (>=0 and <=DeskMotion.Limit))throw new ChartEditException("ORIGIN","请先定位或右键指定相对起点");
            tick=from.Value+(earlier?-tick:tick);
        }
        if(tick is <0 or >DeskMotion.Limit)throw new ChartEditException("BOUNDS","目标超出了 0 到 1000000000 tick");
        return new(tick,lane);
    }
}
internal readonly record struct Landing(long Tick,int Ordinal,int Total,bool Wrapped);

// One index for one immutable frame. Only the requested filter arrays are built.
// Positions are ordered by time. Physical row numbers have no chronological meaning.
internal sealed partial class Locator {
    internal readonly RevisionKey Key;
    readonly record struct Cluster(long Tick,int Start,int Count,int Editable,int Mask);
    readonly Cluster[] groups;
    readonly Item[] ordered;
    readonly int families;
    readonly Dictionary<LocateKind,long[]> cache=new();
    internal int Materialized=>cache.Count;
    internal Locator(Frame f){
        Key=f.Key;
        ordered=f.Items.OrderBy(r=>r.Tick).ThenBy(r=>r.X).ThenBy(r=>r.Index).ToArray();
        var list=new List<Cluster>();
        int i=0;
        while(i<ordered.Length){
            int start=i,editable=0,mask=0;long tick=ordered[start].Tick;
            while(i<ordered.Length&&ordered[i].Tick==tick){
                if(ordered[i++].Reference is {} m){
                    editable++;
                    mask|=m.Short.Type switch{2=>1,3=>2,4=>4,1=>8,7=>16,_=>0};
                }
            }
            families|=mask;
            list.Add(new(tick,start,i-start,editable,mask));
        }
        groups=list.ToArray();
    }
    static bool Include(Cluster g,LocateKind kind)=>kind switch{
        LocateKind.Any=>true,
        LocateKind.Editable=>g.Editable>0,
        LocateKind.Chord=>g.Editable>=2,
        LocateKind.Mixed=>(g.Mask&(g.Mask-1))!=0,
        LocateKind.Flick=>(g.Mask&2)!=0,
        LocateKind.Extra=>(g.Mask&1)!=0,
        LocateKind.Damage=>(g.Mask&4)!=0,
        LocateKind.Protected=>g.Count>g.Editable,
        LocateKind.Tap=>(g.Mask&8)!=0,
        LocateKind.AirUC=>(g.Mask&16)!=0,
        _=>throw new ArgumentOutOfRangeException(nameof(kind))
    };
    long[] Times(LocateKind kind){
        // Older charts have neither family. Do not materialize two empty
        // indices or scan the entire document on every unsuccessful search.
        if(kind==LocateKind.Tap&&(families&8)==0||kind==LocateKind.AirUC&&(families&16)==0)return [];
        if(!cache.TryGetValue(kind,out var ticks))
            cache.Add(kind,ticks=groups.Where(g=>Include(g,kind)).Select(g=>g.Tick).ToArray());
        return ticks;
    }
    internal Landing Find(RevisionKey key,LocateKind kind,Traverse action,long at){
        Check(key);
        var times=Times(kind);
        if(times.Length==0)throw new ChartEditException("MISS","当前谱面没有符合条件的位置");
        int pos=Array.BinarySearch(times,at);
        int index=action switch{
            Traverse.First=>0,Traverse.Last=>times.Length-1,
            Traverse.Previous=>(pos<0?~pos:pos)-1,Traverse.Next=>pos<0?~pos:pos+1,
            _=>throw new ArgumentOutOfRangeException(nameof(action))
        };
        bool wrap=index<0||index>=times.Length;
        if(wrap)index=index<0?times.Length-1:0;
        return new(times[index],index+1,times.Length,wrap);
    }
    internal int[] At(RevisionKey key,long tick){
        Check(key);
        int i=Array.BinarySearch(Times(LocateKind.Any),tick);
        if(i<0)throw new ChartEditException("MISS","该 tick 没有物件，保留原选区");
        var group=groups[i];
        var result=new int[group.Count];
        for(int j=0;j<result.Length;j++)result[j]=ordered[group.Start+j].Index;
        return result;
    }
    void Check(RevisionKey key){
        if(key!=Key)throw new ChartEditException("STALE","谱面已经改变，请重新定位");
    }
}
internal sealed partial class DeskSession {
    Locator? index;
    (RevisionKey Key,long Tick)? landing;
    internal long? Location=>landing is {} a&&a.Key==Doc.View.Key?a.Tick:Cursor?.Tick;
    internal void LocatedAt(long tick)=>landing=(Doc.View.Key,tick);
    internal bool CursorPinned=>Pin is {} p&&Cursor==p;
    internal void ReleaseAnchor(){pin=null;ClearLocation();FinishEntry(true);}
    internal void RequireReady(){
        if(Router.Captured||!Router.Control.Preview.IsEmpty)
            throw new ChartEditException("CAPTURE","请先完成上一次手势");
    }
    internal void Navigate(ChartPoint point,bool anchor){
        RequireReady();
        if(anchor){SetPin(point,true);return;}
        if(Router.Control.Pattern?.Placement!=null)Router.Control.DiscardPattern();
        pin=null;LocatedAt(point.Tick);
    }
    internal void JumpTo(long tick,int? lane,Func<bool>? dismissDraft){
        RequireReady();
        if(lane is <0 or >15)throw new ChartEditException("LANE","超出轨道范围");
        tick=Math.Clamp(tick,0L,DeskMotion.Limit);
        var point=new ChartPoint(tick,lane??Cursor?.Lane??8);
        if(lane==null)dismissDraft?.Invoke();
        EndViewing(false);
        Router.Anchor(point);
        Origin=DeskMotion.Origin(tick,Range);
        Cursor=point;
        Navigate(point,lane!=null);
    }
    internal void InspectDraft(RepeatDraft plan,bool end){
        RequireReady();
        if(!ReferenceEquals(Router.Control.Pattern,plan))
            throw new ChartEditException("STALE","预览已失效，请重新预览");
        long tick=end?plan.Last:plan.First;
        Origin=Math.Clamp(tick-Range*(end ? .82 : .18),0,DeskMotion.Limit-Range);
        Notify($"查看预览{(end?"末端":"起点")} · tick {tick} · 未提交");
    }
    internal void ClearLocation()=>landing=null;
    internal Locator Index(){
        var frame=Doc.View;
        if(index==null||index.Key!=frame.Key)index=new Locator(frame);
        return index;
    }
    internal int SelectAtLocation(RevisionKey key,long tick){
        if(Router.Captured||!Router.Control.Preview.IsEmpty)
            throw new ChartEditException("CAPTURE","请先结束当前手势");
        var ids=Index().At(key,tick);
        Router.Control.SelectAt(key,false,ids);
        return ids.Length;
    }
}
