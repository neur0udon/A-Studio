using System.Globalization;
using System.Security.Cryptography;
using Chuni.Core;
using Chuni.Core.Binary;
using Chuni.Core.Text;

namespace M11;

public enum Kind { Unknown, Tap, ExTap, Flick, Damage, Hold, Slide, Air, Reserved, AirSlide, Crush }
public readonly record struct Node(Kind Kind, double Tick, float X, float Width, float Height,
                                   int Axis, string Role, bool Hidden = false, int Tint=0, uint? Extra=null)
{
    public bool Elevated => Kind is Kind.Air or Kind.AirSlide or Kind.Crush;
}
public sealed record SpanNote(Node Start, Node End, Node[] Controls, bool Hidden)
{
    public double Min { get; } = Controls.Select(n=>n.Tick).Append(Start.Tick).Append(End.Tick).Min();
    public double Max { get; } = Controls.Select(n=>n.Tick).Append(Start.Tick).Append(End.Tick).Max();
}
public record Meter(long Bar, int Top, int Bottom);
public record ChartInfo(string Format, string Hash, int Lines, int Records, int Curves, int Masks,
    int Hidden, int Crush, int Uncertain, int UnmatchedMasks, string[] Warnings, string Title, int EventCount, string[] MaskBits, int ExplicitCurves, int ExtraWords);

internal sealed record Parsed(MgcfDocument? Text,MgxcLayout? Binary);
public sealed class Chart
{
    public ChartInfo Info { get; }
    public double AudioOffset {get;init;}
    public string Preroll {get;init;}="";
    public required string Difficulty {get;init;}
    public required string SongId {get;init;}
    public required string Audio {get;init;}
    public required string Level {get;init;}
    public required string Artist {get;init;}
    public Timing Time {get;}
    public Node[] Physical {get;}
    public Node[] Nodes { get; }
    public SpanNote[] Spans { get; }
    public double Last { get; }
    public Meter[] Meters { get; }
    readonly double[] maxEnd;

    internal Chart(ChartInfo info, Node[] nodes, SpanNote[] spans, Meter[] meters, List<Tempo> tempos)
    {
        Info = info;
        Physical=nodes;
        Nodes = nodes.OrderBy(n=>n.Tick).ToArray();
        Spans = spans.OrderBy(s=>s.Min).ToArray();
        Last = Nodes.Length == 0 ? 0 : Nodes[^1].Tick;
        Meters = meters.Prepend(new(0,4,4)).Where(m=>m.Bar>=0 && m.Top is >0 and <=4096 &&
            m.Bottom is >0 and <=64).GroupBy(m=>m.Bar).OrderBy(g=>g.Key).Select(g=>g.Last()).ToArray();
        Time=new Timing(Meters,tempos);
        maxEnd = new double[Spans.Length];
        Build(0,Spans.Length);
    }

    double Build(int lo,int hi)
    {
        if (lo==hi) return double.NegativeInfinity;
        int mid=(lo+hi)/2;
        return maxEnd[mid]=Math.Max(Spans[mid].Max,Math.Max(Build(lo,mid),Build(mid+1,hi)));
    }

    public void Query(double from,double to,List<SpanNote> hits)
    {
        hits.Clear();
        Search(0,Spans.Length,from,to,hits);
    }
    void Search(int lo,int hi,double from,double to,List<SpanNote> hits)
    {
        int mid=(lo+hi)/2;
        if(lo==hi || maxEnd[mid]<from || Spans[lo].Min>to) return;
        Search(lo,mid,from,to,hits);
        if(Spans[mid].Max>=from && Spans[mid].Min<=to) hits.Add(Spans[mid]);
        Search(mid+1,hi,from,to,hits);
    }
    public int First(double tick)
    {
        int lo=0,hi=Nodes.Length;
        while(lo<hi) { int m=(lo+hi)/2; if(Nodes[m].Tick<tick)lo=m+1;else hi=m; }
        return lo;
    }
    public static Chart Read(string file)
    {
        Paths.Check(file);
        if(!File.Exists(file)) throw new FileNotFoundException($"谱面不存在或已改名，请重新定位文件。{file}");
        return Parse(Corpus.ReadBytes(file));
    }

    public static Chart Parse(byte[] data)=>Parse(data,out _);
    internal static Chart Parse(byte[] data,out Parsed image)
    {
        var detect=FormatDetector.Detect(data);
        if(detect.Mode==Access.Reject) throw new InvalidDataException($"{detect.Code} · {detect.Message}");
        List<Tempo> tempos=[];
        double offset=0;string preroll="";
        string diff="",song="",bgm="",artist="",level="";
        List<Node> nodes=[];
        List<SpanNote> spans=[];
        List<Meter> meters=[];
        HashSet<string> warnings=[];
        int lines=0, masks=0, matched=0, uncertain=0;
        string format,title="";
        int events=0,explicitCount=0;
        string[] maskBits=[];
        void PathSegments(List<Node> chain, string? bits=null, bool all=false)
        {
            if (chain.Count<2) return;
            var first=chain[0];
            List<Node> controls=[];
            int segment=0;
            foreach(var end in chain.Skip(1))
            {
                if(end.Role=="CC") { controls.Add(end); continue; }
                bool hidden=all || first.Hidden || (bits!=null && segment<bits.Length && bits[segment]=='1');
                // ST and LC remain endpoints. Smooth only for visual comparison.
                if(controls.Count>32)throw new InvalidDataException("单段 CC 多于 32 个");
                if(controls.Count>0) explicitCount++;
                else if(first.Kind==Kind.Slide && chain.Count>2 && first.X!=end.X)
                {
                    controls.Add(first with {Tick=first.Tick+(end.Tick-first.Tick)/3,Role="AUTO"});
                    controls.Add(end with {Tick=end.Tick-(end.Tick-first.Tick)/3,Role="AUTO"});
                }
                spans.Add(new(first,end,controls.ToArray(),hidden));
                first=end;
                controls.Clear();
                segment++;
            }
            if(controls.Count>0) { warnings.Add("orphan control"); uncertain++; }
            if(bits!=null && bits.Length!=segment) { warnings.Add("xns1 length"); uncertain++; }
        }

        if(detect.Kind==ChartKind.MgxcBinary)
        {
            var doc=MgxcLayout.Inspect(data);image=new(null,doc);
            format="MGXC/"+doc.Marker;
            if(doc.Marker==2) warnings.Add("标记 2 横坐标按 +5 暂绘");
            if(!doc.MatchesRebuild(data)) throw new InvalidDataException("MGXC 结构重组失败");
            var bindings=doc.ValidateBindings();
            string Field(string tag) {
                var a=doc.Metadata.FirstOrDefault(x=>x.Tag==tag)?.Field;
                if(a is null)return "";
                return a.Type==4?new System.Text.UTF8Encoding(false,true).GetString(a.Extra.Span).TrimEnd('\0'):
                    a.Integer?.ToString(CultureInfo.InvariantCulture)??"";
            }
            offset=doc.Metadata.FirstOrDefault(x=>x.Tag=="wvof")?.Field.Real??0;
            preroll=Field("lcpy").Contains("MGR_PREROLL=BAR1_V1")?"已含首小节":"原始时刻";
            if(!doc.Events.Any(x=>x.Tag=="bpm ") && doc.Metadata.FirstOrDefault(x=>x.Tag=="mbpm")?.Field.Real is double bpmMain)
                tempos.Add(new(0,bpmMain));
            diff=Field("diff");song=Field("sgid");bgm=Field("wvfn");artist=Field("arts");level=Field("plvl");
            foreach(var ev in doc.Events.Where(e=>e.Tag=="bpm "))
                tempos.Add(new(ev.Values[0].Integer!.Value,ev.Values[1].Real!.Value));
            if(doc.Chunks.Any(c=>!c.Known)) warnings.Add("存在未解析扩展块");
            foreach(var ev in doc.Events.Where(e=>e.Tag=="beat"))
                meters.Add(new(ev.Values[0].Integer!.Value, (int)ev.Values[1].Integer!.Value,
                               (int)ev.Values[2].Integer!.Value));
            masks=doc.Masks.Count;

            var indexed=bindings.ToDictionary(b=>b.Target.StartRecordIndex,b=>b.Mask.Bits);
            maskBits=bindings.Select(b=>b.Mask.Bits).ToArray();
            events=doc.Events.Count;
            title=Field("titl");
            // Maintain physical order. Never associate xns1 solely by its key or time.
            Dictionary<(Kind,int),List<Node>> open=[];
            foreach(var raw in doc.Notes)
            {
                var kind=(Kind)raw.Kind;
                if(kind==Kind.Reserved && doc.Marker==2 && !warnings.Contains("类型 8 仅标示原始端点"))
                    warnings.Add("类型 8 仅标示原始端点");
                if(kind==Kind.Reserved && doc.Marker!=2) throw new InvalidDataException($"dat2 @0x{raw.Offset:X} 未识别的类型 8");
                string role=raw.Phase switch {1=>"BG",2=>"ST",3=>"LC",4=>"CC",5=>"EN",_=>"N"};
                if(raw.Phase==4) warnings.Add("phase 4 preview mapping");
                var n=new Node(kind, raw.Tick, doc.Marker==4?raw.Byte7:raw.Byte5, raw.Width,
                    raw.HeightWord/10f,unchecked((int)raw.Axis),role,kind==Kind.Slide && role=="BG" && raw.Variation==0x23,raw.Variation,raw.Extra);
                nodes.Add(n);
                if(kind is not (Kind.Slide or Kind.Crush or Kind.Hold or Kind.AirSlide)) continue;
                var key=(kind,n.Axis);
                if(role=="BG")
                {
                    if(open.ContainsKey(key)) { warnings.Add("overlapping chains"); uncertain++; }
                    open[key]=[n];
                }
                else if(open.TryGetValue(key,out var chain))
                {
                    if(kind==Kind.Crush) { n=n with {Tint=chain[0].Tint}; nodes[^1]=n; }
                    chain.Add(n);
                    if(role!="EN") continue;
                    var root=chain[0];
                    string? bits=null;
                    if(kind==Kind.Slide)
                    {
                        if(indexed.TryGetValue(nodes.Count-chain.Count,out bits)) matched++;
                    }
                    PathSegments(chain,bits,root.Hidden);
                    open.Remove(key);
                }
                else { warnings.Add("orphan chain"); uncertain++; }
            }
            if(open.Count!=0){ warnings.Add("unclosed chain"); uncertain+=open.Count; }
            if(matched!=masks) throw new InvalidDataException("xns1 绑定与可视路径不一致");
        }
        else
        {
            var doc=MgcfDocument.Parse(data);image=new(doc,null);
            if(!data.AsSpan().SequenceEqual(doc.Rebuild())) throw new InvalidDataException("MGCF0 roundtrip mismatch");
            title=doc.Rows.FirstOrDefault(r=>r.Fields[0]=="TITLE")?.Fields[1]??"";
            string Field(string name)=>doc.Rows.FirstOrDefault(r=>r.Fields[0]==name)?.Fields.ElementAtOrDefault(1)??"";
            var shift=Field("BGMOFFSET");
            if(shift.Length>0 && !double.TryParse(shift,NumberStyles.Float,CultureInfo.InvariantCulture,out offset))
                throw new InvalidDataException("无效 BGMOFFSET");
            preroll=Field("SOFFSET")=="0"?"无预留":"文本原时刻";
            if(!doc.Rows.Any(x=>x.Timing?.Kind=="BPM") && double.TryParse(Field("MAINBPM"),NumberStyles.Float,CultureInfo.InvariantCulture,out double main))
                tempos.Add(new(0,main));
            diff=Field("DIFFICULTY");song=Field("SONGID");bgm=Field("BGM");artist=Field("ARTIST");level=Field("PLAYLEVEL");
            events=doc.Rows.Count(r=>r.Timing!=null);
            lines=doc.Rows.Count; format="MGCF0/V2";
            Dictionary<int,List<Node>> paths=[];
            foreach(var row in doc.Rows)
            {
                if(row.Timing is {Kind:"BEAT", Numerator:int top, Denominator:int bottom} beat)
                    meters.Add(new(beat.Position,top,bottom));
                if(row.Timing is {Kind:"BPM",Value:{} value} bpm)
                    tempos.Add(new(bpm.Position,double.Parse(value.Token,CultureInfo.InvariantCulture)));
                if(row.Kind==RowKind.Opaque && row.Section==Section.Notes)
                    throw new InvalidDataException($"NOTES 第 {row.Number} 行未知音符 {row.Fields[0]}");
                if(row.Note is not {} note) continue;
                var k=note.Kind switch { "t"=>Kind.Tap,"e"=>Kind.ExTap,"f"=>Kind.Flick,"d"=>Kind.Damage,
                    "h"=>Kind.Hold,"s"=>Kind.Slide,"a"=>Kind.Air,"S"=>Kind.AirSlide,"C"=>Kind.Crush,_=>Kind.Unknown };
                if(k==Kind.Unknown)throw new InvalidDataException($"第 {row.Number} 行未知类型 {note.Kind}");
                float h=float.Parse(note.Height.Token,CultureInfo.InvariantCulture);
                if(!float.IsFinite(h)) throw new InvalidDataException("Nonfinite height");
                var n=new Node(k,note.Tick,note.X,note.Width,h,note.Timeline,note.LongAttr,k==Kind.Slide && note.Variation==127,note.Variation,note.OptionValue is int opt?unchecked((uint)opt):null);
                nodes.Add(n);
                if(k is not (Kind.Slide or Kind.Hold or Kind.Crush or Kind.AirSlide)) continue;
                if(n.Role=="BG") paths[row.Number]=[n];
                else if(note.ParentLine is int parent && paths.TryGetValue(parent,out var chain) && chain[0].Kind==k)
                {
                    if(k==Kind.Crush) { n=n with {Tint=chain[0].Tint};nodes[^1]=n; }
                    chain.Add(n);
                    paths[row.Number]=chain;
                    if(n.Role is "EN" or "EX") PathSegments(chain);
                }
                else { warnings.Add("unlinked text node"); uncertain++; }
            }
            foreach(var chain in paths.Values.Distinct())
                if(chain[^1].Role is not ("EN" or "EX"))
                    throw new InvalidDataException($"{chain[0].Kind} tick {chain[0].Tick} 缺少终点");
        }
        if(nodes.Count==0)throw new InvalidDataException("无可显示音符，请检查 NOTES / dat2。未建立浏览会话");
        if(uncertain>0)throw new InvalidDataException("长物件关系异常 · "+string.Join(" / ",warnings));
        if(meters.Any(m=>m.Bar<0 || m.Top is <1 or >4096 || m.Bottom is <1 or >64))
            throw new InvalidDataException("BEAT 小节或拍号超出支持范围");
        if(nodes.Any(n=>n.Width<=0 || n.X<0 || n.Width+n.X>16 || Math.Abs(n.Tick)>1000000000))
            throw new InvalidDataException("音符超出轨道或刻度范围");
        var info=new ChartInfo(format,Convert.ToHexStringLower(SHA256.HashData(data)),lines,nodes.Count,
            spans.Count(s=>s.Controls.Length!=0 && s.Start.Kind==Kind.Slide),masks,spans.Count(s=>s.Hidden),
            nodes.Count(n=>n.Kind==Kind.Crush),uncertain,masks-matched,warnings.ToArray(),title,events,maskBits,explicitCount,nodes.Count(n=>n.Extra!=null));
        return new(info,nodes.ToArray(),spans.ToArray(),meters.ToArray(),tempos)
        { AudioOffset=offset,Preroll=preroll,Difficulty=diff,SongId=song,Audio=bgm,Artist=artist,Level=level };
    }
}
