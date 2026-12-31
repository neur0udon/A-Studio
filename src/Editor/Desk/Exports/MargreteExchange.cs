using System.Globalization;
using System.Text;
using LaneMap = System.Collections.Immutable.ImmutableSortedDictionary<int,AStudio.RowStyleR7>;
using Row = AStudio.MargreteRow;

namespace AStudio;

internal sealed record MargreteIssue(bool Error,long Tick,string Object,string Message) {
    internal bool Conversion{get;init;}
    internal string Label=>Error?"需修改":Conversion?"转换":"提示";
    public override string ToString()=>(Error?"无法写入":Label)+"  ·  "+(Tick<0?"":Tick+" t  ·  ")+Object+"  "+Message;
}
internal sealed record MargreteResult(string Source,int Revision,int Physical,int Paths,int Output,
    byte[]? File,int Errors,int Notices,MargreteIssue[] Details){
    internal int Unmounted{get;init;}
    internal int AddedTaps{get;init;}
    internal int ConversionCount{get;init;}
    internal MargreteIssue[] Conversions{get;init;}=[];
    internal bool LooseArrows=>Unmounted>AddedTaps;
    internal string Summary=>File==null?$"有 {Errors} 项不能原样写入，未生成谱面":
        LooseArrows?$"可写入 MGXC，但有 {Unmounted-AddedTaps} 个 AIR 没有地面挂靠":
        $"可写入 {Output} 条原生记录"+(Notices==0?"":$"  ·  {Notices} 条提示");
    internal string Report(){
        var list=new StringBuilder();
        list.AppendLine(DeskIdentity.Name+"  /  Margrete 2.4.0  /  MGXC 4")
            .AppendLine(Summary).AppendLine($"工程 r{Revision}，原生 {Physical} 条，工程层 {Paths} 个对象")
            .AppendLine($"工作谱 SHA-256  {Source}");
        if(File!=null)list.AppendLine("互通谱 SHA-256  "+LabFiles.Digest(File));
        list.AppendLine("此检查依据本机编辑器的保存和 UGC 输出行为。游戏内判定未经验证。")
            .AppendLine("原工程、历史和线稿不变。请继续用「导出」保存可恢复的工程。");
        foreach(var issue in Details)list.AppendLine(issue.ToString());
        if(Errors+Notices>Details.Length)list.AppendLine($"其余 {Errors+Notices-Details.Length} 项未展开。");
        if(ConversionCount>0){
            list.AppendLine().AppendLine($"转换明细（{ConversionCount} 项，仅作用于互通副本）");
            foreach(var item in Conversions)list.AppendLine(item.ToString());
            if(ConversionCount>Conversions.Length)list.AppendLine($"另有 {ConversionCount-Conversions.Length} 项未展开。");
        }
        return list.ToString();
    }
}

// A separate, strict export. Original short-key snapshots and .paths.json
// remain the recovery format. A failed conversion publishes a report only.
internal sealed class MargreteExchange {
    readonly record struct Foot(uint Tick,int X,int Width,uint Axis=0) {
        internal static Foot Of(Row r)=>new(r.Tick,r.X,r.Width,r.Axis);
    }
    sealed class Group(Row[] notes,bool original=false){
        internal readonly Row[] Notes=notes;
        internal readonly bool Original=original;
        internal Row Start=>Notes[0];
        internal Row End=>Notes[^1];
        internal Group? Link;
        internal string? Mask;
        internal bool Used;
    }
    const int MaxDetails=500;
    readonly List<MargreteIssue> errors=[],notices=[],conversions=[];
    int failures,warnings,converted;
    readonly List<Group> groups=[];
    readonly Dictionary<Foot,Queue<Group>> arrows=[];
    readonly Dictionary<Foot,Group> ground=[];
    readonly Dictionary<Foot,byte> extras=[];
    readonly Dictionary<Foot,byte?> groundEx=[];
    readonly List<Group> air=[];
    static string Name(int k)=>k switch{1=>"Tap",2=>"ExTap",3=>"Flick",4=>"Damage",5=>"Hold",6=>"Slide",
        7=>"AIR",8=>"Air Hold",9=>"Air Slide",10=>"Crush",_=>"未知"};
    void Error(long tick,string kind,string message){
        failures++;if(errors.Count<MaxDetails)errors.Add(new(true,tick,kind,message));
    }
    void Warn(long tick,string kind,string message){
        warnings++;if(notices.Count<MaxDetails)notices.Add(new(false,tick,kind,message));
    }
    void Converted(long tick,string kind,string message){
        converted++;
        if(conversions.Count<MaxDetails)conversions.Add(new(false,tick,kind,message){Conversion=true});
    }
    static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    internal static MargreteResult Create(Document doc,InkPath[] paths,LaneMap offsets,bool addBases=false)=>
        CreateClock813(doc,paths,offsets,addBases,null);
    internal static MargreteResult CreateClock813(Document doc,InkPath[] paths,LaneMap offsets,bool addBases,
        (long Tick,double Bpm)[]? tempos){
        var frame=doc.View;
        var input=doc.Snapshot(frame.Key);
        Require(frame.Layout=="B"&&LabFiles.Digest(input)==frame.Key.Hash,"预览后的工作谱已改变。");
        var exchange=new MargreteExchange();
        return exchange.Convert(input,frame,paths,offsets,addBases,tempos);
    }
    MargreteResult Convert(byte[] bytes,Frame frame,InkPath[] paths,LaneMap offsets,bool addBases,
        (long Tick,double Bpm)[]? tempos){
        var origin=new MargreteBinary(bytes);
        if(origin.Projected)origin=new MargreteBinary(origin.Restore(out _));
        if(origin.EditableOrigin)origin=new MargreteBinary(origin.WithoutOriginR8());
        byte[] cleaned=origin.WithoutLastExport(out bool removed);
        if(removed){
            origin=new MargreteBinary(cleaned);
            Warn(-1,"文件","副本已移除上次 UGC 导出的本机路径。");
        }
        Row[] records=origin.Rows;
        Require(records.Length==frame.Items.Length,"谱面记录与当前工作台不同。");
        foreach(var path in paths)path.Validate();
        int strokeCount=paths.Length;
        if(paths.Any(p=>p.SharedHead813)){
            if(tempos==null&&paths.Any(p=>p.SharedHead813&&p.Pen=="hold"))
                tempos=MargreteSeams813.BaseTempos(bytes);
            paths=MargreteSeams813.ForExport(paths,Error,Converted,records,tempos);
        }
        if(!origin.HighPrecisionR8()&&!origin.StudioBlankR8()){
            var spatial=paths.FirstOrDefault(p=>p.Pen is "line" or "crush" or "airhold");
            if(spatial!=null)
                Error(spatial.First,spatial.Pen=="line"?"Air Slide":spatial.Pen=="crush"?"Crush":"Air Hold","原谱高度单位和当前版本不同。请在 Margrete 2.4.0 另存后重新导入，以免高度变成十倍。");
            else if(records.Any(r=>r.Kind is 8 or 9 or 10))
                Warn(-1,"高度","原谱高度单位未经验证，仅保留原始高度记录。");
        }
        // Preserve non-air chain order. xns1 masks refer to Slide ordinals.
        for(int i=0;i<records.Length;i++){
            var row=records[i];var item=frame.Items[i];
            Require(item.Tick==row.Tick&&item.X==row.X&&item.Width==row.Width,"原生记录顺序已变化。");
            offsets.TryGetValue(i,out var style);
            if(style.Units!=0&&style.Units%1_000_000==0&&
                MargreteGrid.TrySpan(row.X+style.Units/1_000_000d,row.Width,out int effective)){
                records[i]=row=row with{X=checked((byte)effective)};
            }else if(style.Units!=0){
                string x=(item.X+style.Units/1_000_000d+item.Width*.5).ToString("0.######",CultureInfo.InvariantCulture);
                Error(row.Tick,Name(row.Kind),style.Units%1_000_000==0?
                    $"中心 X {x}、键宽 {item.Width} 使用工程偏移。Margrete 需要 0～16 内的整数边界，.astudio 可保留当前坐标。":
                    $"中心 X {x} 与键宽 {item.Width} 无法对齐整数边界。");
            }
            if(row.Kind==7){
                if(item.Reference?.Short.Kind==Variant.AirUC){
                    byte d=style.Lean switch{-1=>7,1=>8,_=>2};
                    row=row with{Direction=d,Modifier=style.Inverted?(byte)1:(byte)0};
                    records[i]=row;
                }else if(MargreteAirCode.FromBinary(row.Direction)==null)
                    Warn(row.Tick,"AIR",$"原谱方向码 {row.Direction} 未确认，按原记录保留。");
            }
        }
        // The anchor test must see the effective direction after applying
        // the user's per-row lean, just as the preview does.
        if(failures==0)paths=MargreteSeams813.Reconnect(paths,records,Warn,Converted);
        foreach(var path in paths)path.Validate();
        for(int i=0;i<records.Length;){
            int first=i;var r=records[i++];
            if(r.Kind is 5 or 6 or 8 or 9 or 10){
                Require(r.Phase==1,$"{r.Tick} t 原生长线没有合法起点。");
                while(i<records.Length&&records[i].Kind==r.Kind&&records[i].Phase is 2 or 3 or 4)i++;
                Require(i<records.Length&&records[i].Kind==r.Kind&&records[i].Phase is 5 or 6,
                    $"{r.Tick} t 原生长线不是连续的完整记录。");
                i++;
            }
            Add(new(records[first..i],true));
        }

        foreach(var v in paths.Where(p=>p.Pen=="tap")){
            var n=v.Nodes[0];
            int kind=v.Ex?2:1;
            if(Span(n,kind,false,0) is {} foot)
                Add(new([Note(kind,0,n.Tick,foot.X,foot.W,direction:v.Ex?v.TapEffectR8??(byte)2:(byte)0)]));
        }
        foreach(var v in paths.Where(p=>p.Pen is "hold" or "slide" or "crush"))AddPath(v);
        foreach(var v in paths.Where(p=>ArrowGlyph.Valid(p.Pen)))AddArrow(v);
        // Reserve each physical pair before resolving unpaired H/S or new
        // lines. A coincident physical arrow can be consumed only once.
        Group? previous=null;
        foreach(var g in groups){
            if(g.Original&&g.Start.Kind is 8 or 9&&previous is {Start.Kind:7} a&&
                Foot.Of(g.Start)==Foot.Of(a.Start))Bind(g,a);
            previous=g;
        }
        foreach(var native in air)if(!native.Used)Pair(native);
        foreach(var v in paths.Where(p=>p.Pen=="airhold"))AddPath(v);
        foreach(var v in paths.Where(p=>p.Pen=="line"))AddPath(v);

        int added=0,missing=0;
        foreach(var bucket in groups.Where(g=>g.Start.Kind==7).GroupBy(g=>Foot.Of(g.Start)).ToArray()){
            var key=bucket.Key;
            if(bucket.Count()>1){
                Error(key.Tick,"AIR",$"中心 X {key.X+key.Width*.5:0.#}、宽 {key.Width} 有多个同位箭头，原生挂靠不唯一。请移开或移除重复项。");
                continue;
            }
            if(ground.ContainsKey(key))continue;
            var arrow=bucket.First();
            missing++;
            var name=arrow.Link==null?"AIR":Name(arrow.Link.Start.Kind);
            var position=$"中心 X {key.X+key.Width*.5:0.#}、宽 {key.Width}";
            if(addBases){
                Add(new([Note(1,0,key.Tick,key.X,key.Width) with{Axis=key.Axis}]));
                added++;
                Warn(key.Tick,name,$"仅在副本增加 Tap，{position}。会多一次地面判定。");
            }else if(arrow.Link!=null)
                Error(key.Tick,name,$"起点缺少底键，{position}。请补底键或勾选仅在副本补 Tap。");
            else Warn(key.Tick,"AIR",$"独立箭头，{position}，没有地面挂靠。2.50 实测纯 AIR 谱不显示物件。可对齐短键或长键尾，也可仅在副本补 Tap。");
        }
        if(groups.Count==0&&failures==0)Error(-1,"工程","空谱请使用工程导出。");

        byte[]? file=null;int count=0;
        if(failures==0){
            var ordered=new List<Row>(records.Length);
            WriteBlocks(ordered);
            Require(ordered.Count==groups.Sum(g=>g.Notes.Length),"互通副本中存在未绑定的 AIR 长线。");
            var masks=new List<MargreteMaskR8>();
            int index=0;
            foreach(var s in groups)if(s.Start.Kind==6){
                if(s.Mask is {} bits)masks.Add(new(index,s.Start,bits));
                index++;
            }
            file=new MargreteBinary(origin.Replace(ordered)).ForExchange(masks);
            var round=new MargreteBinary(file);
            Require(!round.Projected&&round.Rows.SequenceEqual(ordered),"互通谱面记录回读不一致。");
            var work=MargreteBinary.Prepare(file);
            var view=new Document(work);
            Require(view.View.Items.Length==ordered.Count&&view.Snapshot(view.View.Key).AsSpan().SequenceEqual(work),
                "编辑器无法重新读取生成的互通副本。");
            var actual=M11.Chart.Parse(work);
            MargreteBinary.Preview(work,actual);
            count=ordered.Count;
        }
        return new(frame.Key.Hash,frame.Key.Revision,records.Length,strokeCount,count,file,failures,warnings,
            errors.Concat(notices).Take(MaxDetails).OrderByDescending(i=>i.Error).ThenBy(i=>i.Tick).ToArray()){
            Unmounted=missing,AddedTaps=added,ConversionCount=converted,
            Conversions=conversions.OrderBy(i=>i.Tick).ToArray()
        };
    }

    // The reader associates an AIR record with the preceding host, even
    // when that host is a later Crush. Such a file may reopen without any
    // diagnostic, then lose all of those AIR events on the next UGC export.
    // Place free AIR first, and serialize each base, arrow and line together.
    // The relative order of ground groups (including xns1 Slide masks) stays fixed.
    void WriteBlocks(List<Row> ordered){
        var mounted=new Dictionary<Group,List<Group>>();
        var loose=new List<Group>();
        foreach(var arrow in groups){
            if(arrow.Start.Kind!=7)continue;
            if(!ground.TryGetValue(Foot.Of(arrow.Start),out var host)){
                loose.Add(arrow);continue;
            }
            if(!mounted.TryGetValue(host,out var list))mounted.Add(host,list=[]);
            list.Add(arrow);
        }
        void WriteArrow(Group arrow){
            ordered.Add(arrow.Start);
            if(arrow.Link is {} line)ordered.AddRange(line.Notes);
        }
        foreach(var arrow in loose.OrderBy(g=>g.Link!=null).ThenBy(g=>g.Start.Tick))WriteArrow(arrow);
        foreach(var g in groups){
            if(g.Start.Kind is 7 or 8 or 9)continue;
            ordered.AddRange(g.Notes);
            if(mounted.TryGetValue(g,out var list))
                foreach(var arrow in list)WriteArrow(arrow);
        }
    }

    void Add(Group g){
        var start=g.Start;
        var key=Foot.Of(start);
        if(start.Kind is 1 or 2 or 3 or 4){
            // An explicit key takes priority over a coincident long tail.
            if(!ground.TryGetValue(key,out var host)||host.Start.Kind is 5 or 6)ground[key]=g;
        }
        if(start.Kind==5&&g.End.Phase==5||start.Kind==6&&g.End.Phase is 5 or 6)
            ground.TryAdd(Foot.Of(g.End),g);
        if(start.Kind==2)extras.TryAdd(key,start.Direction);
        if(start.Kind==7){
            if(!arrows.TryGetValue(key,out var q))arrows.Add(key,q=new());
            q.Enqueue(g);
        }
        if(start.Kind is 8 or 9)air.Add(g);
        if(start.Kind==5&&(start.X!=g.End.X||start.Width!=g.End.Width))
            Warn(g.End.Tick,"Hold","尾部位置或宽度与头部不同，UGC 的 Hold 尾部没有独立坐标。");
        for(int i=1;i<g.Notes.Length;i++){
            var r=g.Notes[i];
            if(r.Tick==g.Notes[i-1].Tick)
                Warn(r.Tick,Name(r.Kind),"同拍节点已保留，Margrete 校对会报告步进时间无效。");
            if(r.Phase==4)Warn(r.Tick,Name(r.Kind),"原谱的贝塞尔控制点保留在 MGXC 中，本机 UGC 输出未保留该控制点。");
        }
        groups.Add(g);
    }
    Group? Available(Foot key){
        if(!arrows.TryGetValue(key,out var q))return null;
        while(q.TryPeek(out var g)&&g.Used)q.Dequeue();
        return q.TryPeek(out var result)?result:null;
    }
    void Bind(Group line,Group arrow){
        Require(!arrow.Used&&!line.Used&&Foot.Of(arrow.Start)==Foot.Of(line.Start),"AIR 绑定重复或位置不同。");
        arrow.Used=line.Used=true;
        arrow.Link=line;
        if(arrow.Start.Direction!=2)
            Warn(arrow.Start.Tick,Name(line.Start.Kind),"已保留起点箭头的方向，原生 UGC 合成长线时不单独输出方向。");
    }
    void Pair(Group line){
        var head=line.Start;
        var key=Foot.Of(head);
        var arrow=Available(key);
        if(arrow==null){
            var up=head with{Kind=7,Phase=0,Direction=2,Modifier=0,Variation=0,Flags=0,Height=80,Interval=null};
            arrow=new([up]);Add(arrow);
            Warn(head.Tick,Name(head.Kind),"副本会将隐含起点写为同位置 Up，避免 UGC 只剩尾部。");
        }else if(line.Original)
            Warn(head.Tick,Name(head.Kind),"副本将原本分开的箭头与长线连续写入，避免多出独立箭头。");
        Bind(line,arrow);
    }

    static Row Note(int kind,int phase,long tick,int x,int w,int z=80,byte direction=0,byte modifier=0,byte color=0,uint? interval=null)=>
        new((byte)kind,(byte)phase,direction,modifier,color,0,checked((byte)w),checked((byte)x),(uint)z,checked((uint)tick),0,interval);
    void AddArrow(InkPath path){
        var n=path.Nodes[0];
        if(!MargreteGrid.TrySpan(n.LaneX,n.Width,out int x)){
            Error(n.Tick,"AIR",$"中心 X {n.AxisX:0.######} 与键宽 {n.Width} 无法对齐整数边界。");return;
        }
        Require(MargreteAirCode.TryEncode(path.Pen,out _,out byte side),"缺少 AIR 方向。");
        Add(new([Note(7,0,n.Tick,x,n.Width,direction:side,modifier:path.Inverted?(byte)1:(byte)0)]));
    }
    (int X,int W)? Span(PenNode n,int kind,bool head,int preferred){
        if(kind!=9){
            if(MargreteGrid.TrySpan(n.LaneX,n.Width,out var left))return(left,n.Width);
            Error(n.Tick,Name(kind),$"中心 X {n.AxisX:0.######} 或宽度 {n.Width} 无法表示，需要 0～16 以内的整数边界。");
            return null;
        }
        if(n.NativeWidthR8!=0)preferred=n.NativeWidthR8;
        if(!MargreteGrid.TryCentre(n.AxisX,preferred,out int x,out int width)){
            Error(n.Tick,Name(kind),$"中心 X {n.AxisX:0.######} 无法表示，原生线使用 0.5～15.5 的整数或半格。");
            return null;
        }
        if(head){
            (int,int)? under=null,match=null;
            int count=0;
            for(int w=1;w<=16;w++){
                if(!MargreteGrid.TrySpan(n.AxisX-w*.5,w,out int l))continue;
                var f=new Foot(checked((uint)n.Tick),l,w);
                if(Available(f)!=null){match??=(l,w);count++;}
                if(ground.ContainsKey(f))under??=(l,w);
            }
            if(count>1)Warn(n.Tick,"Air Slide","同轴有多个未绑定箭头，沿用工作台顺序匹配最窄的一枚。");
            return match??under??(x,width);
        }
        return(x,width);
    }

    void AddPath(InkPath path){
        int kind=path.Pen switch{"hold"=>5,"slide"=>6,"airhold"=>8,"line"=>9,"crush"=>10,_=>throw new InvalidDataException("未知线型。")};
        var name=Name(kind);
        int errorsBefore=failures;
        if(path.Nodes.Length==1){
            Error(path.First,name,"原生长线需要尾点，单点请再放一次尾部。");return;
        }
        if(kind==6&&path.Nodes[0].Guide)
            Error(path.First,name,"无头 Slide 无法确定前段。请核对接点时间、中心、键宽和挂靠，或恢复独立起点按键。");
        uint? interval=null;
        if(kind==10){
            interval=path.CrushInterval;
            if(interval==null){
                long[] hits=path.Nodes.Where(n=>!n.Guide).Select(n=>n.Tick).ToArray();
                if(!MargreteInterval.TryEncode(path.First,path.Last,hits,out uint period))
                    Error(path.First,name,"当前节点判定不是从头部开始的等间隔序列。可选无判定、仅头或按间隔。");
                else interval=period;
            }
        }
        var shape=new MargreteCurve.Measure();
        var points=MargreteCurve.Expand(path,kind,shape);
        var result=new List<Row>();
        int preferred=path.Nodes[0].Width;
        int idx=0;
        int total=points.Count;
        foreach(var (n,hit) in points){
            bool first=idx++==0;
            bool last=idx==total;
            var fit=Span(n,kind,first,preferred);
            if(kind==9&&hit&&!first){
                int keyWidth=path.HitWidth813(n);
                if(!MargreteGrid.TrySpan(n.AxisX-keyWidth*.5,keyWidth,out int left)){
                    Error(n.Tick,"Air Action",$"中心 X {n.AxisX:0.######} 与键宽 {keyWidth} 无法对齐整数边界。整数中心用偶数宽，半格中心用奇数宽，且不要超出 0～16。");
                    continue;
                }
                fit=(left,keyWidth);
            }
            int z=80;
            if(kind is 9 or 10&&!MargreteGrid.TryHeight(n.HeightZ,out z)){
                Error(n.Tick,name,$"Z {n.HeightZ:0.######} 不在已验证的 0～8、步长 0.1 范围。");continue;
            }
            if(fit==null)continue;
            var (x,w)=fit.Value;
            if(first)preferred=w;
            bool softEnd=kind==6?n.Guide:kind is 8 or 9&&!hit;
            int phase=first?1:last?softEnd?6:5:
                kind is 8 or 9?hit?2:3:kind==10?n.NativeStepR8?2:3:n.Guide?3:2;
            bool crush=first&&kind==10;
            result.Add(Note(kind,phase,n.Tick,x,w,z,modifier:crush?path.CrushSpin:(byte)0,
                color:crush?path.CrushColor:(byte)0,interval:crush?interval:null));
        }
        if(failures!=errorsBefore)return;
        var group=new Group(result.ToArray());
        if(shape.Segments!=0||shape.RoundedActions!=0){
            int tickIndex=Array.FindIndex(path.Nodes,n=>n.Curve!=0);
            long tick=tickIndex>0?path.Nodes[tickIndex-1].Tick:path.First;
            string info=shape.Segments==0?"直线":$"{shape.Segments} 段缓动，新增 {shape.Controls} 个无判定控制点";
            if(shape.Limited813!=0)info+=$"。{shape.Limited813} 段回弹在轨道、高度或键宽边界处截停，与预览一致";
            if(shape.RoundedActions!=0)info+=$"。{shape.RoundedActions} 个 Action 就近对齐原生坐标，时间不变";
            static string Bound(double v)=>(Math.Ceiling(v*1000)/1000).ToString("0.###",CultureInfo.InvariantCulture);
            info+=$"。最大偏差 X ≤ {Bound(shape.X)}"+(kind==6?"":$"，Z ≤ {Bound(shape.Z)}")+"。";
            if(shape.Segments>0&&shape.Controls==0&&shape.X+shape.Z>1e-8)
                info+="该段受格距或时长限制，按现有节点连线。";
            if(shape.Limited813!=0||shape.RoundedActions!=0||
                shape.Segments>0&&shape.Controls==0&&shape.X+shape.Z>1e-8)Warn(tick,name,info);
            else Converted(tick,name,info);
        }
        if(kind==6&&points.Skip(1).Any(p=>p.Node.HideLineR8)){
            if(points.Skip(1).All(p=>p.Node.HideLineR8))group.Notes[0]=group.Start with{Variation=35};
            else if(points.Count-1>ushort.MaxValue-24)
                Error(path.First,name,"分段中线数量超出原生记录容量。");
            else group.Mask=new string(points.Skip(1).Select(p=>p.Node.HideLineR8?'1':'0').ToArray());
        }
        if(kind is 5 or 6){
            var key=Foot.Of(group.Start);
            byte? requested=path.Ex?path.TapEffectR8??(byte)2:null;
            if(groundEx.TryGetValue(key,out var prior)&&prior!=requested)
                Error(path.First,name,prior==null||requested==null
                    ?"同位置同宽的长键共享 ExTap，不能分别启用和关闭 EX。"
                    :"同拍、同位置、同宽的 EX 长键共用一颗 ExTap，请将背景效果设为相同方向。");
            else if(groundEx.TryAdd(key,requested)&&requested is byte effect){
                // A separate native or hand-drawn ExTap owns this slot in legacy projects.
                if(!extras.TryGetValue(key,out var existing))
                    Add(new([Note(2,0,path.First,key.X,key.Width,direction:effect)]));
                else if(existing!=effect)
                    Warn(path.First,name,"同位置同宽已有独立 ExTap，导出沿用它的背景效果。要改变方向，请同时修改该 ExTap。");
            }else if(!path.Ex&&extras.ContainsKey(key))
                Warn(path.First,name,"同位置同宽已有 ExTap，Margrete 会同时识别为 EX 起点。");
        }
        Add(group);
        if(kind is 8 or 9)Pair(group);
    }
}
