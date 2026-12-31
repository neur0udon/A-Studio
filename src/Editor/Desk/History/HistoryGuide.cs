namespace AStudio;

internal sealed record HistoryGuide(HistoryHint? Undo,HistoryHint? Redo);
internal sealed record HistoryHint(int Revision,string Label,int Count,long Tick,int Lane,
    long LastTick,int EndLane,string Detail){
    internal ImmutableArray<HistorySpot> Spots {get;init;}=[];
}
internal sealed record HistorySpot(Shape Site,bool Restoring);

internal sealed partial class Document
{
    // One index per document. Only a published ledger entry can change it.
    HistoryGuideIndex? guideIndex;

    internal HistoryGuide Guide(RevisionKey key){
        lock(gate){
            Expect(key);
            return (guideIndex??=new()).Read(ledger,frame,SourceHash);
        }
    }

    sealed class HistoryGuideIndex
    {
        // path contains zero-based ledger indices of original edit entries.
        // [0,position) is applied, [position,end) can be redone, the rest is spare storage.
        readonly List<int> path=[];
        int scanned,position,end;
        HistoryGuide? cached;

        internal HistoryGuide Read(List<Entry> entries,Frame view,string source){
            if(entries.Count!=view.Key.Revision||scanned>entries.Count)throw Inconsistent();
            if(cached!=null&&scanned==entries.Count)return cached;
            cached=null;
            for(;scanned<entries.Count;scanned++){
                var e=entries[scanned];
                if(e.Revision!=scanned+1||e.Before!=(scanned==0?source:entries[scanned-1].After)||
                   e.Before==e.After)throw Inconsistent();
                switch(e.Mode){
                    case "edit" when e.Changes.Length>0:
                        if(position==path.Count)path.Add(scanned);
                        else path[position]=scanned;
                        // A new edit after undo makes the entire old suffix unreachable.
                        end=++position;
                        break;
                    case "undo" when position>0&&e.Changes.Length==0:{
                        var original=entries[path[position-1]];
                        if(e.Before!=original.After||e.After!=original.Before)throw Inconsistent();
                        position--;
                        break;
                    }
                    case "redo" when position<end&&e.Changes.Length==0:{
                        var original=entries[path[position]];
                        if(e.Before!=original.Before||e.After!=original.After)throw Inconsistent();
                        position++;
                        break;
                    }
                    default:throw Inconsistent();
                }
            }
            if(position!=view.UndoCount||end-position!=view.RedoCount||
               view.Key.Hash!=(scanned==0?source:entries[scanned-1].After))throw Inconsistent();
            var undo=position==0?null:Describe(entries[path[position-1]],true);
            var redo=position==end?null:Describe(entries[path[position]],false);
            return cached=new HistoryGuide(undo,redo);
        }

        static InvalidDataException Inconsistent()=>new("已提交的操作记录与当前撤销、重做状态不一致。");

        [Flags]
        enum Effect { None=0,Add=1,Remove=2,Move=4,Width=8,Turn=16 }

        struct Bounds
        {
            internal long Tick,LastTick;
            internal int Lane,EndLane,Count;
            internal void Include(Shape n){
                int right=n.X+n.Width-1;
                if(Count++==0){
                    Tick=LastTick=n.Tick;
                    Lane=n.X;
                    EndLane=right;
                    return;
                }
                Tick=Math.Min(Tick,n.Tick);
                LastTick=Math.Max(LastTick,n.Tick);
                Lane=Math.Min(Lane,n.X);
                EndLane=Math.Max(EndLane,right);
            }
            internal readonly string Location(){
                string time=Tick==LastTick?$"{Tick}":$"{Tick}–{LastTick}";
                string lanes=Lane==EndLane?$"{Lane:D2}":$"{Lane:D2}–{EndLane:D2}";
                return $"tick {time} · X {lanes}";
            }
        }

        static string Kind(Variant kind){
            var code=ShortCodes.Get(kind);
            return code.Token switch{
                "f"=>"FLICK "+code.Dir,
                "e"=>"ExTAP "+code.Dir,
                "d"=>"DAMAGE",
                "t"=>"TAP",
                "a"=>"AIR "+code.Dir,
                _=>throw Inconsistent()
            };
        }

        // Summaries are bounded by the number of supported variants, not the number of rows.
        sealed class Side
        {
            readonly Dictionary<Variant,int> kinds=[];
            Bounds area;
            int minWidth=16,maxWidth;
            internal void Include(Shape n){
                area.Include(n);
                kinds[n.Kind]=kinds.GetValueOrDefault(n.Kind)+1;
                minWidth=Math.Min(minWidth,n.Width);
                maxWidth=Math.Max(maxWidth,n.Width);
            }
            internal string Text(){
                string types=string.Join("、",kinds.OrderBy(p=>p.Key).Select(p=>
                    p.Value==1?Kind(p.Key):$"{Kind(p.Key)}×{p.Value}"));
                string width=minWidth==maxWidth?$"{minWidth}":$"{minWidth}–{maxWidth}";
                return $"{types} · {area.Location()} · 宽 {width}";
            }
        }

        static HistoryHint Describe(Entry edit,bool undo){
            var here=new Bounds();
            var spots=ImmutableArray.CreateBuilder<HistorySpot>(edit.Changes.Length);
            var before=new Side();
            var after=new Side();
            Effect effect=Effect.None;
            int added=0,removed=0;
            Change? sample=null;
            foreach(var change in edit.Changes){
                Shape? from=undo?change.After:change.Before;
                Shape? to=undo?change.Before:change.After;
                // Navigate before walking the stack. Absent rows point to their restoration site.
                here.Include(from??to??throw Inconsistent());
                spots.Add(new HistorySpot((from??to)!,from==null));
                if(from!=null)before.Include(from);
                if(to!=null)after.Include(to);
                if(from==null){effect|=Effect.Add;added++;continue;}
                if(to==null){effect|=Effect.Remove;removed++;continue;}
                sample??=change;
                if(from.Tick!=to.Tick||from.X!=to.X)effect|=Effect.Move;
                if(from.Width!=to.Width)effect|=Effect.Width;
                if(from.Kind!=to.Kind)effect|=Effect.Turn;
            }
            int count=edit.Changes.Length;
            string verb=effect switch{
                Effect.Add=>"新增",Effect.Remove=>"移除",Effect.Move=>"移动",
                Effect.Width=>"改宽",Effect.Turn=>"改向",Effect.None=>throw Inconsistent(),
                _=>"调整"
            };
            string result=undo?"撤销后":"重做后";
            string detail;
            if(effect==Effect.Add)detail=$"{result}新增 {after.Text()}";
            else if(effect==Effect.Remove)detail=$"{result}移除 {before.Text()}";
            else{
                string left=before.Text(),right=after.Text();
                detail=$"当前 {left} → {result} {right}";
                if(added+removed>0)detail+=$"（新增 {added} 枚，移除 {removed} 枚）";
                // A mirror or a redistribution can preserve the collective footprint.
                if(left==right&&sample is { Before:{} a,After:{} b }){
                    if(undo)(a,b)=(b,a);
                    detail+=$"。其中一枚 {One(a)} → {One(b)}";
                }
            }
            return new(edit.Revision,$"{verb} {count} 枚",count,here.Tick,here.Lane,
                here.LastTick,here.EndLane,detail){Spots=spots.MoveToImmutable()};
        }

        static string One(Shape n)=>$"{Kind(n.Kind)} · tick {n.Tick} · X {n.X:D2} · 宽 {n.Width}";
    }
}
