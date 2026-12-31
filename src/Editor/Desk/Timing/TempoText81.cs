using System.Globalization;

namespace AStudio;

internal sealed record TempoText81((long Tick,double Bpm)[] Tempos,(int Bar,int Top,int Bottom)[] Meters)
{
    // Old path layers use BPM changes for both motion and music. Only an
    // explicit base separates the two, including when all BPMs are positive.
    internal double? BaseBpm813{get;init;}
    internal (long Tick,double Bpm)[] ClockTempos813=>BaseBpm813 is double rate
        ?Tempos.Select(t=>(t.Tick,Bpm:rate)).ToArray():Tempos;

    static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
    static InvalidDataException Error(int line,string message)=>
        new(line>0?$"第 {line} 行，{message}":message);

    static int Number(string text,int line,string name,int min,int max){
        if(text.Contains('\0')||!int.TryParse(text,NumberStyles.None,Invariant,out int n)||n<min||n>max)
            throw Error(line,$"{name}应为 {min} 到 {max} 的整数。");
        return n;
    }
    static void CheckRate(double value,int line,bool motion){
        if(motion){
            if(!double.IsFinite(value))throw Error(line,"物件 BPM 应为有限数值，可为零或负数。");
            return;
        }
        if(!(value>0)||!double.IsFinite(value*8)||!double.IsFinite(DeskMotion.Limit/(value*8)))
            throw Error(line,"BPM 应为正数，且不能超出播放时钟的范围。");
    }
    static double CheckBase813(double value,int line){
        if(!(value>0)||!double.IsFinite(value*8)||!double.IsFinite(DeskMotion.Limit/(value*8)))
            throw Error(line,"音乐基准 BPM 应为可用的有限正数。");
        return value;
    }
    internal static double ReadBase813(string text,int line){
        if(text.Contains('\0')||!double.TryParse(text,NumberStyles.Float,Invariant,out double value))
            throw Error(line,"音乐基准 BPM 应为数字，小数点请用英文句点。");
        return CheckBase813(value,line);
    }
    static void CheckTick(long tick,int line){
        if(tick is <0 or >DeskMotion.Limit)
            throw Error(line,$"位置超出画布范围（0 到 {DeskMotion.Limit} tick）。");
    }

    // Keep exact segment origins like the grid. A rounded grid mark is not
    // an editable event address when the bar starts on a fractional tick.
    sealed class Bars
    {
        readonly (int Bar,int Top,int Bottom)[] meters;
        readonly MeterOrigin[] starts;
        internal Bars((int Bar,int Top,int Bottom)[] source,Dictionary<int,int>? lines=null){
            meters=source;
            starts=new MeterOrigin[source.Length];
            if(source.Length==0||source[0].Bar!=0)throw Error(1,"缺少第 0 小节的 @BEAT。");
            var start=MeterOrigin.Zero;
            for(int i=0;i<meters.Length;i++){
                var m=meters[i];
                int line=lines?[m.Bar]??0;
                if(m.Top is <1 or >4096||m.Bottom is <1 or >64)
                    throw Error(line,"拍号的分子范围为 1 到 4096，分母范围为 1 到 64。");
                if(i>0){
                    var prev=meters[i-1];
                    if(m.Bar<=prev.Bar)throw Error(line,"拍号的小节号应严格递增。");
                    start=start.AddBars(m.Bar-prev.Bar,prev.Top,prev.Bottom);
                    if(start.Numerator>DeskMotion.Limit*start.Denominator)
                        throw Error(line,"拍号所在小节超出画布范围。");
                }
                starts[i]=start;
            }
        }
        internal long At(int bar,int offset,int line){
            if(bar<0)throw Error(line,"小节号不能为负数。");
            int lo=0,hi=meters.Length;
            while(lo+1<hi){
                int mid=lo+(hi-lo)/2;
                if(meters[mid].Bar<=bar)lo=mid;else hi=mid;
            }
            var m=meters[lo];
            var start=starts[lo].AddBars(bar-m.Bar,m.Top,m.Bottom);
            if(start.Numerator>DeskMotion.Limit*start.Denominator)
                throw Error(line,"小节起点超出画布范围。");
            if(!start.Denominator.IsOne)
                throw Error(line,$"第 {bar} 小节起点不是整数 tick，请用 @BPM 绝对tick BPM。");
            if((long)offset*m.Bottom>=1920L*m.Top)
                throw Error(line,$"节内 tick 超出第 {bar} 小节的 {m.Top}/{m.Bottom} 拍范围。");
            long tick=(long)start.Numerator+offset;
            CheckTick(tick,line);
            return tick;
        }
        internal (int Bar,MeterOrigin Start) Find(long tick){
            CheckTick(tick,0);
            int lo=0,hi=meters.Length;
            while(lo+1<hi){
                int mid=lo+(hi-lo)/2;
                if(starts[mid].Numerator<=tick*starts[mid].Denominator)lo=mid;else hi=mid;
            }
            var m=meters[lo];
            var a=starts[lo];
            int count=(int)(((tick*a.Denominator-a.Numerator)*m.Bottom)/(a.Denominator*1920*m.Top));
            return (checked(m.Bar+count),a.AddBars(count,m.Top,m.Bottom));
        }
        internal string Address(long tick){
            var (bar,start)=Find(tick);
            return start.Denominator.IsOne
                ?FormattableString.Invariant($"{bar}'{tick-(long)start.Numerator}")
                :tick.ToString(Invariant);
        }
        internal long MeterTick(int index)=>starts[index].Mark();
    }

    internal static TempoText81 Parse(IEnumerable<string> lines){
        // Read the path-only metadata first so legacy rows retain their
        // original validation, line numbers and canonical representation.
        var rows=lines as IReadOnlyList<string>??lines.ToArray();
        double? rate=null;
        int baseLine=0;
        for(int i=0;i<rows.Count;i++){
            if(!rows[i].AsSpan().TrimStart().StartsWith("@BASE",StringComparison.Ordinal))continue;
            if(rows[i].Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries) is not ["@BASE",var token])
                throw Error(i+1,"音乐基准应写作 @BASE BPM。");
            if(baseLine!=0)throw Error(i+1,$"音乐基准 @BASE 与第 {baseLine} 行重复。");
            baseLine=i+1;
            rate=ReadBase813(token,baseLine);
        }
        return ParseRows813(rows,rate,baseLine);
    }
    internal static TempoText81 ParseEditor813(IEnumerable<string> lines,string baseText)=>
        ParseRows813(lines,ReadBase813(baseText,0),0);
    // Only the interactive panel takes absolute ticks for both row types.
    // Stored rows, history, and interchange still address meters by bar.
    internal static TempoText81 ParsePanel913(IEnumerable<string> lines,string baseText)=>
        ParseRows813(lines,ReadBase813(baseText,0),0,panelTicks:true);

    static (int Bar,int Top,int Bottom)[] PanelMeters913(
        (int Position,int Top,int Bottom)[] rows,Dictionary<int,int> lines){
        var meters=new (int Bar,int Top,int Bottom)[rows.Length];
        var start=MeterOrigin.Zero;
        int bar=0;
        for(int i=0;i<rows.Length;i++){
            var (tick,top,bottom)=rows[i];
            if(i>0){
                // Locate the closest bar using the exact previous origin.
                // Round only its displayed grid mark, never the accumulated time.
                var prev=meters[i-1];
                var distance=(tick*start.Denominator-start.Numerator)*prev.Bottom;
                var length=start.Denominator*1920*prev.Top;
                int count=Math.Max(1,checked((int)((2*distance+length)/(2*length))));
                start=start.AddBars(count,prev.Top,prev.Bottom);
                if(start.Numerator>DeskMotion.Limit*start.Denominator)
                    throw Error(lines[tick],"拍号所在的小节起点超出画布范围。");
                long edge=start.Mark();
                if(edge!=tick)
                    throw Error(lines[tick],$"拍号需放在小节起点，{tick} t 不在边界上，可填 {edge}。");
                bar=checked(bar+count);
            }
            meters[i]=(bar,top,bottom);
        }
        return meters;
    }
    static TempoText81 ParseRows813(IEnumerable<string> lines,double? baseBpm,int baseLine,bool panelTicks=false){
        var beats=new List<(int Position,int Top,int Bottom)>();
        var beatLines=new Dictionary<int,int>();
        var pending=new List<(string Address,double Bpm,int Line)>();
        int line=0;
        foreach(string raw in lines){
            line++;
            if(line==baseLine)continue;
            var fields=raw.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if(fields.Length==0)continue;
            if(fields[0]=="@BASE")throw Error(line,"请在音乐基准 BPM 输入框填写，事件行不能包含 @BASE。");
            if(beats.Count+pending.Count>=500_000)throw Error(line,"速度和拍号事件合计超过 500000 条。");
            if(fields is ["@BEAT",var measure,var top,var bottom]){
                int at=panelTicks?Number(measure,line,"拍号位置 tick",0,(int)DeskMotion.Limit):Number(measure,line,"小节号",0,int.MaxValue);
                if(!beatLines.TryAdd(at,line))throw Error(line,panelTicks
                    ?$"{at} t 的拍号与第 {beatLines[at]} 行重复。"
                    :$"第 {at} 小节的拍号与第 {beatLines[at]} 行重复。");
                beats.Add((at,Number(top,line,"拍号分子",1,4096),Number(bottom,line,"拍号分母",1,64)));
            }else if(fields is ["@BPM",var address,var rate]){
                if(rate.Contains('\0')||!double.TryParse(rate,NumberStyles.Float,Invariant,out double bpm))
                    throw Error(line,"BPM 应为数字，小数点请用英文句点。");
                CheckRate(bpm,line,baseBpm.HasValue);
                pending.Add((address,bpm,line));
            }else throw Error(line,panelTicks?"请填写 @BPM tick BPM 或 @BEAT tick 分子 分母。":
                "请填写 @BPM 小节号'节内tick BPM 或 @BEAT 小节号 分子 分母。");
        }
        if(!beatLines.ContainsKey(0))throw Error(beatLines.Values.FirstOrDefault(1),
            panelTicks?"缺少起始拍号 @BEAT 0。":"缺少第 0 小节的 @BEAT。");
        var ordered=beats.OrderBy(m=>m.Position).ToArray();
        (int Bar,int Top,int Bottom)[] meters=panelTicks?PanelMeters913(ordered,beatLines):ordered;
        var bars=panelTicks?null:new Bars(meters,beatLines);
        var tempos=new List<(long Tick,double Bpm)>();
        var tempoLines=new Dictionary<long,int>();
        foreach(var (address,bpm,n) in pending){
            long tick=bars==null?Number(address,n,"BPM 位置 tick",0,(int)DeskMotion.Limit):address.Split('\'') switch {
                [var absolute]=>Number(absolute,n,"绝对 tick",0,(int)DeskMotion.Limit),
                [var bar,var offset]=>bars.At(Number(bar,n,"小节号",0,int.MaxValue),
                    Number(offset,n,"节内 tick",0,(int)DeskMotion.Limit),n),
                _=>throw Error(n,"位置应写作 小节号'节内tick 或绝对 tick。")
            };
            if(!tempoLines.TryAdd(tick,n))throw Error(n,$"在 {tick} tick 的 BPM 与第 {tempoLines[tick]} 行重复。");
            tempos.Add((tick,bpm));
        }
        if(!tempoLines.ContainsKey(0))throw Error(pending.Count==0?1:pending[0].Line,
            panelTicks?"缺少起始速度 @BPM 0。":"缺少起始速度 @BPM 0'0。");
        tempos.Sort(static (a,b)=>a.Tick.CompareTo(b.Tick));
        if(baseBpm.HasValue)return new(tempos.ToArray(),meters){BaseBpm813=baseBpm};
        double seconds=0;
        for(int i=1;i<tempos.Count;i++){
            var prev=tempos[i-1];
            double next=seconds+(tempos[i].Tick-prev.Tick)/(prev.Bpm*8);
            if(!double.IsFinite(next)||next<=seconds)
                throw Error(tempoLines[tempos[i].Tick],"速度变化超出播放时钟的精度范围。");
            seconds=next;
        }
        return new(tempos.ToArray(),meters);
    }

    static string FormatRate813(double bpm){
        var value=bpm.ToString("F5",Invariant);
        return double.Parse(value,Invariant)==bpm?value:bpm.ToString("R",Invariant);
    }
    string BpmLine(Bars bars,long tick,double bpm){
        CheckRate(bpm,0,BaseBpm813.HasValue);
        return $"@BPM {bars.Address(tick)} {FormatRate813(bpm)}";
    }
    internal string[] Lines(){
        if(BaseBpm813 is not double rate)return EditorLines813();
        var text=FormatRate813(CheckBase813(rate,0));
        return [..EditorLines813(),"@BASE "+text];
    }
    internal string[] EditorLines813(){
        var bars=new Bars(Meters);
        return [..Tempos.Select(t=>BpmLine(bars,t.Tick,t.Bpm)),
            ..Meters.Select(m=>FormattableString.Invariant($"@BEAT {m.Bar} {m.Top} {m.Bottom}"))];
    }
    static string PanelBpm913(long tick,double bpm)=>
        FormattableString.Invariant($"@BPM {tick} {FormatRate813(bpm)}");
    internal string[] PanelLines913(){
        var bars=new Bars(Meters);
        return [..Tempos.Select(t=>PanelBpm913(t.Tick,t.Bpm)),
            ..Meters.Select((m,i)=>FormattableString.Invariant($"@BEAT {bars.MeterTick(i)} {m.Top} {m.Bottom}"))];
    }
    internal long AtBar(int bar)=>new Bars(Meters).At(bar,0,0);
    internal int BarAt(long tick)=>new Bars(Meters).Find(tick).Bar;
    double RateAt(long tick){
        CheckTick(tick,0);
        if(Tempos.Length==0||Tempos[0].Tick!=0)throw Error(0,"缺少起始速度 @BPM 0'0。");
        int lo=0,hi=Tempos.Length;
        while(lo+1<hi){
            int mid=lo+(hi-lo)/2;
            if(Tempos[mid].Tick<=tick)lo=mid;else hi=mid;
        }
        return Tempos[lo].Bpm;
    }
    internal string NewBpm(long tick)=>BpmLine(new Bars(Meters),tick,RateAt(tick));
    internal string NewPanelBpm913(long tick)=>PanelBpm913(tick,RateAt(tick));
}
