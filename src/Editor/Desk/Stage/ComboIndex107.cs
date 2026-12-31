using M11;

namespace AStudio;

internal static class AirHeads110 {
    // AxisX and LaneX differ by half the width. Normalize after that
    // arithmetic so both representations compare at the editor's precision.
    internal static double KeyX(double x)=>Math.Round(x,6);

    // An SLC/SXC terminal still anchors AIR. A guide at the head or in
    // the middle of the same Slide only describes the ribbon's geometry.
    internal static bool GroundAnchor(InkPath path,int i)=>!path.Nodes[i].Guide||
        path.Pen=="slide"&&i>0&&i==path.Nodes.Length-1;
    internal static bool GroundTail(Node n)=>n.Kind switch {
        Kind.Hold=>n.Role=="EN",
        Kind.Slide=>n.Role is "EN" or "EX",
        _=>false
    };

    // Resolve every physical arrow once. Native starts and Holds need their
    // exact footprint. A Slide needs just a time and axis, even in old files.
    internal static void Resolve(Chart? chart,InkPath[] paths,
        Action<long,double,int>? onset=null,Action<InkPath,double,int>? joined=null,
        Func<int,double>? laneX=null){
        var arrows=new Dictionary<(long Tick,double X,int Width),int>();
        void Remember(long tick,double x,int width){
            x=KeyX(x);
            var key=(tick,x,width);
            arrows[key]=arrows.GetValueOrDefault(key)+1;
            onset?.Invoke(tick,x,width);
        }
        bool Take(long tick,double x,int width){
            var key=(tick,x,width);
            if(!arrows.TryGetValue(key,out int count))return false;
            if(count==1)arrows.Remove(key);else arrows[key]=count-1;
            return true;
        }
        if(chart!=null)for(int i=0;i<chart.Physical.Length;i++){
            var n=chart.Physical[i];
            if(n.Kind==Kind.Air&&n.Role!="CC")Remember((long)n.Tick,laneX?.Invoke(i)??n.X,(int)n.Width);
        }
        foreach(var v in paths)if(ArrowGlyph.Valid(v.Pen)){
            var n=v.Nodes[0];Remember(n.Tick,n.LaneX,n.Width);
        }
        if(chart!=null)foreach(var part in chart.Spans){
            var n=part.Start;
            if(n.Kind!=Kind.AirSlide||n.Role!="BG")continue;
            double x=KeyX(n.X);
            if(!Take((long)n.Tick,x,(int)n.Width)){
                onset?.Invoke((long)n.Tick,x,(int)n.Width);
            }
        }
        foreach(var v in paths)if(v.Pen=="airhold"&&!v.SharedHead813){
            var n=v.Nodes[0];
            double x=KeyX(n.LaneX);
            if(Take(n.Tick,x,n.Width))joined?.Invoke(v,x,n.Width);
            else{
                onset?.Invoke(n.Tick,x,n.Width);
            }
        }
        foreach(var v in paths)if(v.Pen=="line"&&!v.SharedHead813){
            var n=v.Nodes[0];
            // Arrow widths are 1..16. Probe in a stable order for coincident
            // axes and return the actual arrow footprint for JoinedArrow109.
            int match=0;
            if(arrows.Count>0)for(int width=1;width<=16;width++){
                if(!Take(n.Tick,KeyX(n.AxisX-width*.5),width))continue;
                match=width;break;
            }
            if(match>0)joined?.Invoke(v,KeyX(n.AxisX-match*.5),match);
            else{
                onset?.Invoke(n.Tick,KeyX(n.AxisX),0);
            }
        }
    }
}

// Predicted full-combo position. Audio is intentionally independent: a chord
// is one sound, but contributes one judgement for each of its members.
internal sealed class ComboIndex
{
    const int MaxDisplayed=99999;
    readonly ComboTimeline815 timeline;
    internal static readonly ComboIndex Empty=new(new ComboTimeline815());
    ComboIndex(ComboTimeline815 clock)=>timeline=clock;
    internal long Total=>timeline.Total;

    // Native MGXC can represent one EX long head with two physical records.
    // The click counts the editor's single EX long note once. An AIR mounted
    // there still has its own sound, and its grading rule is independent.
    Dictionary<long,int>? exHeadPairs92;
    internal int AudibleVoices92(long tick,int voices)=>
        voices>1&&exHeadPairs92!=null&&exHeadPairs92.TryGetValue(tick,out int pairs)
            ?Math.Max(1,voices-pairs):voices;

    // Record the same one-to-one AIR/tail pairing used by the counter. Rendering
    // may visit a note more than once (reverse scroll, previews and multiple
    // views), so it must never consume a pairing itself.
    readonly Dictionary<Guid,Position> inkTails814=new();
    readonly HashSet<int> nativeTails814=new();
    internal bool HasAirTail814(InkPath path)=>path.Pen is "hold" or "slide"&&
        inkTails814.TryGetValue(path.Id,out var expected)&&expected==Key(path.Nodes[^1]);
    internal bool NativeAirTail814(int index)=>nativeTails814.Contains(index);

    internal int At(double tick)=>(int)Math.Min(MaxDisplayed,timeline.At(tick));

    // At 480 PPQ an ordinary 120–239 BPM sustain ticks every 240.
    // A tempo change is observed at the next subdivision origin.
    internal static int Interval(double tempo){
        if(tempo>=960)return 1920;
        if(tempo>=480)return 960;
        if(tempo>=240)return 480;
        if(tempo>=120)return 240;
        if(tempo>=60)return 120;
        if(tempo>=30)return 60;
        if(tempo>=15)return 30;
        if(tempo>=7.5)return 15;
        return 5;
    }

    readonly record struct Position(long Tick,double X,int Width);
    static Position Key(Node n)=>new((long)n.Tick,AirHeads110.KeyX(n.X),(int)n.Width);
    static Position Key(PenNode n)=>new(n.Tick,AirHeads110.KeyX(n.LaneX),n.Width);

    internal static List<List<SpanNote>> Chains(Chart chart,bool crushOnly=false){
        // Keep the parser's actual span and its Bezier controls. Equal
        // endpoints may belong to different overlapping objects.
        var chains=new List<List<SpanNote>>();
        var open=new Dictionary<Node,Queue<List<SpanNote>>>();
        foreach(var part in chart.Spans){
            var a=part.Start;var b=part.End;
            if(a.Kind!=Kind.Crush&&(crushOnly||a.Kind is not (Kind.Hold or Kind.Slide or Kind.AirSlide)))continue;
            List<SpanNote> chain;
            if(a.Role=="BG"){
                chain=[];chains.Add(chain);
            }else if(open.TryGetValue(a,out var pending)&&pending.Count>0)chain=pending.Dequeue();
            else continue;
            chain.Add(part);
            if(b.Role is "EN" or "EX")continue;
            if(!open.TryGetValue(b,out var ends))open[b]=ends=new();
            ends.Enqueue(chain);
        }
        return chains;
    }

    internal static ComboIndex Build(Chart? chart,InkPath[] paths,PreviewTiming timing,
        Func<int,double>? laneX=null,Func<int,string?>? direction=null){
        paths=MargreteSeams813.CountingPaths(paths,chart,laneX,direction);
        var clock=new ComboTimeline815();
        var result=new ComboIndex(clock);
        void Point(long tick)=>clock.Add(tick);
        void Crush(CrushRunR8 run){
            if(run.Interval==0)return;
            if(run.Interval>=int.MaxValue)Point(run.First);
            else clock.AddRun(run.First,run.End,(int)run.Interval);
        }
        int Step(long t)=>Interval(timing.RateAt(t));
        bool Countable(long t,long trimAt)=>trimAt<0||t<=trimAt-Step(t);
        void Span(long from,long to,long trimAt,bool sky=false,bool includeEnd=true){
            if(from>=to)return;
            long at=from+Step(from);
            // In the sky the first intermediate tick after the head or an
            // Action only checks the hold. Later sustain ticks count.
            if(sky&&at<to)at+=Step(at);
            while(at<to&&Countable(at,trimAt)){
                int stride=Step(at);
                long until=Math.Min(to-1,timing.LastRateTick815(at));
                if(trimAt>=0)until=Math.Min(until,trimAt-stride);
                // The first hit after a tempo boundary is scheduled on the
                // preceding grid. Only its successor uses the new stride.
                at=clock.AddRun(at,until,stride)+stride;
            }
            if(includeEnd&&(sky||Countable(to,trimAt)))Point(to);
        }
        var caps=new Dictionary<Position,int>();
        static void Add(Dictionary<Position,int> set,Position p)=>set[p]=set.GetValueOrDefault(p)+1;
        static bool Take(Dictionary<Position,int> set,Position p){
            if(!set.TryGetValue(p,out int n)||n==0)return false;
            set[p]=n-1;return true;
        }
        AirHeads110.Resolve(chart,paths,onset:(tick,x,width)=>{
            Point(tick);Add(caps,new(tick,x,width));
        },laneX:laneX);
        // An implicit Slide start can cover one ground tail on its axis.
        bool Capped(Position p)=>Take(caps,p)||Take(caps,new(p.Tick,AirHeads110.KeyX(p.X+p.Width*.5),0));
        // An MGXC EX long head has a matching ExTap record. When that
        // record hosts an AIR it survives as CHR in addition to HXD/SXD.
        // Otherwise it only qualifies the long head. An editable EX path
        // encodes the same pair with a flag instead of a second record.
        var nativeTails=new Dictionary<Node,int>();
        var mountedShorts=new HashSet<Position>();
        var extraKeys=new HashSet<Position>();
        bool HostsAir(Position p)=>caps.ContainsKey(p)||
            caps.ContainsKey(new(p.Tick,AirHeads110.KeyX(p.X+p.Width*.5),0));
        void Short(Position p,bool ex){
            Point(p.Tick);
            if(ex)extraKeys.Add(p);
            if(caps.Count!=0&&HostsAir(p))mountedShorts.Add(p);
        }
        void GroundHead(Position p){
            if(extraKeys.Remove(p)){
                var pairs=result.exHeadPairs92??=new();
                pairs[p.Tick]=pairs.GetValueOrDefault(p.Tick)+1;
                if(!mountedShorts.Contains(p))return;
            }
            Point(p.Tick);
        }
        if(chart!=null)for(int i=0;i<chart.Physical.Length;i++){
            var node=chart.Physical[i];
            if(node.Kind is not (Kind.Tap or Kind.ExTap or Kind.Flick or Kind.Damage))continue;
            Short(new((long)node.Tick,AirHeads110.KeyX(laneX?.Invoke(i)??node.X),(int)node.Width),
                node.Kind==Kind.ExTap);
        }
        foreach(var v in paths)if(v.Pen=="tap")Short(Key(v.Nodes[0]),v.Ex);
        if(caps.Count!=0)foreach(var v in paths)if(v.ExAnchor814){
            var p=Key(v.Nodes[0]);
            if(HostsAir(p)&&mountedShorts.Add(p))Point(p.Tick);
        }

        if(chart!=null)foreach(var chain in Chains(chart)){
            var a=chain[0].Start;var b=chain[^1].End;
            long begin=(long)a.Tick,end=(long)b.Tick;
            if(a.Kind==Kind.Crush){
                // A numeric density runs through bends. Zero is a visual
                // trace; the sentinel is an attack with no periodic follow-up.
                if(a.Extra is uint span)Crush(new(begin,end,span));
                else{
                    Point(begin);
                    foreach(var part in chain)if(part.End.Role is "ST" or "EN")Point((long)part.End.Tick);
                }
                continue;
            }
            bool sky=a.Kind==Kind.AirSlide;
            // SLC/SXC hides the cap, but the Slide still lasts through its
            // endpoint. Only a matching AIR takes that ground judgement.
            bool softTail=sky&&b.Role=="EX";
            bool caught=AirHeads110.GroundTail(b)&&Capped(Key(b));
            long trim=softTail||caught&&!mountedShorts.Contains(Key(b))?end:-1;
            if(caught)
                nativeTails[b]=nativeTails.GetValueOrDefault(b)+1;
            if(!sky)GroundHead(Key(a));
            bool initialAction=false;
            foreach(var part in chain){
                var node=part.End;
                if(node.Role=="LC")continue;
                long tick=(long)node.Tick;
                // A horizontal AIR edge can end on an explicit Action at
                // the head tick. Count it once, even across multiple corners.
                if(sky&&!initialAction&&tick==(long)a.Tick&&node.Role is "ST" or "EN"){
                    initialAction=true;
                    Point(tick);
                }
                Span(begin,tick,trim,sky,!(softTail&&tick==end));
                begin=tick;
            }
        }
        foreach(var v in paths){
            if(ArrowGlyph.Valid(v.Pen)||v.Pen=="tap")continue;
            if(v.Pen=="crush"){
                if(v.CrushInterval is uint interval)Crush(new(v.First,v.Last,interval));
                else foreach(var node in v.Nodes)if(!node.Guide)Point(node.Tick);
                continue;
            }
            long previous=v.First;
            if(v.Pen is "line" or "airhold"){
                var actions=SkyChange109.Hits(v);
                long trim=actions.Length==0||actions[^1]!=v.Last?v.Last:-1;
                foreach(long t in actions){
                    // An instantaneous first edge after a split has no
                    // sustain interval. Only a real Action scores here.
                    if(t==v.First)Point(t);
                    else Span(previous,t,trim,true);
                    previous=t;
                }
                if(previous<v.Last)Span(previous,v.Last,trim,true,false);
            }else{
                if(!v.SharedHead813&&!v.Nodes[0].Guide)GroundHead(Key(v.Nodes[0]));
                var endKey=Key(v.Nodes[^1]);
                bool caught=AirHeads110.GroundAnchor(v,v.Nodes.Length-1)&&Capped(endKey)&&!mountedShorts.Contains(endKey);
                long trim=caught?v.Last:-1;
                if(caught)result.inkTails814[v.Id]=endKey;
                for(int i=1;i<v.Nodes.Length;i++){
                    // A control point must not reset the sustain cadence.
                    var node=v.Nodes[i];
                    if(node.Guide&&i+1<v.Nodes.Length)continue;
                    Span(previous,node.Tick,trim,includeEnd:AirHeads110.GroundAnchor(v,i));
                    previous=node.Tick;
                }
            }
        }
        if(clock.IsEmpty)return Empty;
        clock.Seal();
        if(chart!=null)for(int i=0;i<chart.Physical.Length&&nativeTails.Count!=0;i++){
            var n=chart.Physical[i];
            if(!nativeTails.TryGetValue(n,out int remaining))continue;
            if(!mountedShorts.Contains(Key(n)))result.nativeTails814.Add(i);
            if(remaining==1)nativeTails.Remove(n);
            else nativeTails[n]=remaining-1;
        }
        return result;
    }
}
