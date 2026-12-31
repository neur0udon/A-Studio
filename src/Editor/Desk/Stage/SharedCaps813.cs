namespace AStudio;

// A shared cap is an editing default between *different* strokes. The two
// records keep their IDs, individual controls and independent undo history.
// Never infer this flag when opening an old project or replaying its journal.
internal static class SharedCaps813 {
    internal readonly record struct Site(string Tool,long Tick,double X,int Width,double Z);
    internal static Site Key(InkPath p,PenNode n)=>new(p.Pen,n.Tick,AirHeads110.KeyX(n.AxisX),
        p.Pen=="line"?0:n.Width,p.Sky?Math.Round(n.HeightZ,6):0);
    static bool Long(InkPath p)=>p.Pen is "slide" or "hold" or "line" or "airhold" or "crush";
    static bool EndHit(InkPath p){
        if(p.Nodes.Length<2||p.First>=p.Last)return false;
        if(p.Pen is "line" or "airhold")return p.Actions is {Length:>0} hits&&hits[^1]==p.Last;
        if(p.Pen=="crush"&&p.CrushInterval is uint gap)
            return gap is >0 and <int.MaxValue&&(p.Last-p.First)%gap==0;
        return (p.Pen is "hold" or "slide" or "crush")&&!p.Nodes[^1].Guide;
    }
    static bool Eligible(InkPath p)=>Long(p)&&!p.Ex&&p.CrushInterval==null&&
        (p.Nodes.Length<2||p.Nodes[1].Tick>p.First);
    internal static bool Match(InkPath first,InkPath second)=>
        first.Id!=second.Id&&first.Last==second.First&&first.Pen==second.Pen&&
        Eligible(second)&&EndHit(first)&&Key(first,first.Nodes[^1])==Key(second,second.Nodes[0]);

    // Air starts attached to an explicit arrow are intentional onsets.
    static bool ArrowAt(InkPath p,InkPath arrow)=>p.Pen is "airhold" or "line"&&
        arrow.First==p.First&&ArrowGlyph.Valid(arrow.Pen)&&
        AirHeads110.KeyX(arrow.Nodes[0].AxisX)==AirHeads110.KeyX(p.Nodes[0].AxisX)&&
        (p.Pen=="line"||arrow.Nodes[0].Width==p.Nodes[0].Width);

    internal static bool CanShare(InkPath[] all,InkPath p){
        if(!Eligible(p))return false;
        bool found=false;
        foreach(var a in all){
            if(ArrowAt(p,a))return false;
            if(a.Id==p.Id)continue;
            if(Match(a,p)){
                if(found)return false;
                found=true;
            }
        }
        return found;
    }
    internal static InkPath Set(InkPath p,bool share){
        if(p.SharedHead813==share&&((p.Pen is not ("slide" or "crush"))||p.Nodes[0].Guide==share))return p;
        var nodes=p.Nodes;
        if(p.Pen is "slide" or "crush"&&nodes[0].Guide!=share){
            nodes=(PenNode[])nodes.Clone();
            nodes[0]=nodes[0] with{Guide=share};
        }
        return p with{SharedHead813=share,Nodes=nodes};
    }
    internal static InkPath Reset(InkPath p)=>p.SharedHead813?Set(p,false):p;

    // The hover is only a preview. A one-point Crush is a real playable
    // object in its own right, until a second vertex has been committed.
    internal static InkPath Draft(InkPath[] all,InkPath p){
        // A separate ground Slide starts with its own pink ramp, including
        // EX. Never mutate the previous stroke during hover or cancellation.
        if(p.Pen=="slide")return p;
        if(!Eligible(p)||p.Pen=="crush"&&p.Nodes.Length==1)return Reset(p);
        if(p.Nodes[0].Guide&&!p.SharedHead813)return p;
        return CanShare(all,p)?Set(p,true):Reset(p);
    }

    internal static bool StartsSlide(InkPath p)=>p.Pen=="slide"&&p.Nodes.Length>=2&&
        p.First<p.Nodes[1].Tick&&!p.SharedHead813&&!p.Nodes[0].Guide;
    internal static bool RestartsAt(InkPath a,InkPath b)=>a.Pen=="slide"&&a.Nodes[^1].Guide&&
        a.Id!=b.Id&&StartsSlide(b)&&Key(a,a.Nodes[^1])==Key(b,b.Nodes[0]);
    internal static InkPath TailGuide(InkPath p,bool hide){
        var nodes=(PenNode[])p.Nodes.Clone();
        nodes[^1]=nodes[^1] with{Guide=hide};
        return p with{Nodes=nodes};
    }

    // A fresh, unambiguous restart keeps the later head. Only the earlier
    // terminal changes, in the very same journal entry as the new stroke.
    // Existing seam choices, including manual overrides, survive moving
    // the group or editing either segment.
    static void SlideStarts(IReadOnlyDictionary<Guid,InkPath> old,InkPath[] after,
        IReadOnlySet<Guid>? autoTails,ref Dictionary<Guid,InkPath>? replacements){
        var starts=new Dictionary<Site,InkPath?>();
        var ends=new Dictionary<Site,InkPath?>();
        foreach(var p in after){
            if(p.Pen!="slide"||p.Nodes.Length<2||p.First>=p.Last)continue;
            var head=Key(p,p.Nodes[0]);var tail=Key(p,p.Nodes[^1]);
            if(!starts.TryAdd(head,p))starts[head]=null;
            if(!ends.TryAdd(tail,p))ends[tail]=null;
        }
        foreach(var (site,previous) in ends){
            if(previous==null)continue;
            var a=replacements?.GetValueOrDefault(previous.Id)??previous;
            bool hidden=a.Nodes[^1].Guide;
            if(hidden&&autoTails?.Contains(a.Id)!=true)continue;
            if(starts.TryGetValue(site,out var next)){
                if(next==null)continue; // Don't guess ownership across branches.
                var b=replacements?.GetValueOrDefault(next.Id)??next;
                if(StartsSlide(b)){
                    if(hidden||old.ContainsKey(b.Id))continue;
                    (replacements??=[])[a.Id]=TailGuide(a,true);
                    continue;
                }
            }
            if(hidden)(replacements??=[])[a.Id]=TailGuide(a,false);
        }
    }

    sealed class Endpoints {
        readonly Dictionary<Site,InkPath?> tails=[];
        readonly HashSet<(long Tick,double X,int Width)> arrows=[];
        internal Endpoints(IEnumerable<InkPath> paths){
            foreach(var p in paths){
                if(ArrowGlyph.Valid(p.Pen)){
                    double x=AirHeads110.KeyX(p.Nodes[0].AxisX);
                    arrows.Add((p.First,x,0));arrows.Add((p.First,x,p.Nodes[0].Width));
                }
                if(!EndHit(p))continue;
                var site=Key(p,p.Nodes[^1]);
                if(!tails.TryAdd(site,p))tails[site]=null;
            }
        }
        internal InkPath? Peer(InkPath p){
            if(!Eligible(p)||p.Nodes.Length<2)return null;
            var k=Key(p,p.Nodes[0]);
            if(p.Pen is "airhold" or "line"&&arrows.Contains((k.Tick,k.X,k.Width)))return null;
            return tails.GetValueOrDefault(k);
        }
    }

    // Resolve against the *final* geometry, once per user operation, before
    // writing either side. An unchanged joint that was manually reopened
    // stays open on the next save, even if both strokes move together.
    internal static InkPath[] Plan(IReadOnlyDictionary<Guid,InkPath> old,InkPath[] put,Guid[] remove,
        bool paste=false,IReadOnlySet<Guid>? autoTails=null){
        if(put.Length+remove.Length==0)return put;
        if(!put.Any(v=>Long(v)||ArrowGlyph.Valid(v.Pen))&&
            !remove.Any(id=>old.TryGetValue(id,out var v)&&(Long(v)||ArrowGlyph.Valid(v.Pen))))return put;
        var changed=new HashSet<Guid>(remove);
        foreach(var v in put)if(!changed.Add(v.Id))return put; // Journal validation supplies the diagnostic.
        var after=old.Values.Where(v=>!changed.Contains(v.Id)).Concat(put).ToArray();
        var before=new Endpoints(old.Values);
        var now=new Endpoints(after);
        Dictionary<Guid,InkPath>? replacements=null;
        foreach(var p in after){
            if(!Long(p))continue;
            var peer=now.Peer(p);
            bool exists=old.TryGetValue(p.Id,out var prior);
            var next=p;
            if(p.SharedHead813){
                if(peer==null||p.Pen is "crush" or "slide"&&!p.Nodes[0].Guide)next=Reset(p);
            }else if((p.Pen!="slide"||paste)&&peer!=null&&!p.Nodes[0].Guide&&(!paste||!exists)){
                // A new contact defaults to one cap. A deliberate head toggle
                // at an existing contact wins over this automatic default.
                var was=exists?before.Peer(prior!):null;
                if(was==null||was.Id!=peer.Id&&Key(was,was.Nodes[^1])!=Key(peer,peer.Nodes[^1]))
                    next=Set(p,true);
            }
            if(!ReferenceEquals(p,next))(replacements??=[]).Add(p.Id,next);
        }
        // A mixed native paste may not rewrite an existing ground path.
        if(!paste&&(put.Any(p=>p.Pen=="slide")||
           remove.Any(id=>old.TryGetValue(id,out var p)&&p.Pen=="slide")))
            SlideStarts(old,after,autoTails,ref replacements);
        if(replacements==null)return put;
        var final=new List<InkPath>(put.Length+replacements.Count);
        foreach(var p in put)final.Add(replacements.Remove(p.Id,out var value)?value:p);
        final.AddRange(replacements.Values);
        return [..final];
    }
}
