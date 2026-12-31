using Chuni.Core.Binary;
using static System.Buffers.Binary.BinaryPrimitives;

namespace AStudio;

// Replace a complete timing map in a private MGXC/4 copy. MargreteBinary.Prepare
// only projects dat2/metadata in place and appends A8HS, so the original event
// and property offsets remain valid for native and already projected files.
internal static class MargreteTiming81
{
    internal static byte[] Replace(byte[] work,(long Tick,double Bpm)[] tempos,(int Bar,int Top,int Bottom)[] meters)=>
        ReplaceCore(work,tempos,meters,null);

    internal static byte[] ReplaceMotion813(byte[] work,TempoText81 table){
        if(table.BaseBpm813 is not double rate||!(rate>0)||!double.IsFinite(rate*8)||
            !double.IsFinite(DeskMotion.Limit/(rate*8)))
            throw new InvalidDataException("音乐基准 BPM 应为正数且不能超出播放时钟范围，无法导出 MGXC。");
        if(table.Tempos.Length==0||table.Tempos[0].Tick!=0)
            throw new InvalidDataException("起始物件 BPM 必须位于谱面起点。");
        if(1L+table.Tempos.Length+table.Meters.Length>500_000)
            throw new InvalidDataException("替换后 MGXC 事件总数超过 50 万。");
        var motion=new (long Tick,double Ratio)[table.Tempos.Length];
        long previous=-1;
        for(int i=0;i<motion.Length;i++){
            var (tick,bpm)=table.Tempos[i];
            if(tick<=previous||tick>DeskMotion.Limit)
                throw new InvalidDataException("物件 BPM 的位置须在画布范围内并严格递增。");
            double ratio=bpm/rate;
            if(!double.IsFinite(ratio)||bpm!=0&&ratio==0)
                throw new InvalidDataException($"{tick} t 的滚速倍率超出 MGXC 数值范围，无法导出。工程仍可保存。");
            motion[i]=(tick,ratio);
            previous=tick;
        }
        return ReplaceCore(work,[(0,rate)],table.Meters,motion);
    }

    static bool MainMotion813(ChartEvent e)=>e.Tag=="til "&&e.Values[0].Integer==0;

    // The native and projected forms share evnt byte for byte. Skip dat2,
    // metadata and private chunks even for very large charts. Inspect only
    // the event block with the same schema checks as the full MGXC decoder.
    internal static (long Tick,double Ratio)[] ReadMotion813(byte[] raw){
        if(!MargreteBinary.IsBinary(raw))return [];
        _=MargreteBinary.TagsR8(raw); // validates the chunk bounds without reading notes
        for(int p=12;p<raw.Length;){
            int size=ReadInt32LittleEndian(raw.AsSpan(p+4));
            if(!raw.AsSpan(p,4).SequenceEqual("evnt"u8)){p+=8+size;continue;}
            if(raw.AsSpan(p+8,size).IndexOf("til "u8)<0)return [];
            // Empty meta (8-byte terminator) and dat2 around the original evnt.
            var eventsOnly=new byte[44+size];
            raw.AsSpan(0,12).CopyTo(eventsOnly);
            WriteInt32LittleEndian(eventsOnly.AsSpan(4),eventsOnly.Length-8);
            "meta"u8.CopyTo(eventsOnly.AsSpan(12));
            WriteInt32LittleEndian(eventsOnly.AsSpan(16),8);
            raw.AsSpan(p,8+size).CopyTo(eventsOnly.AsSpan(28));
            "dat2"u8.CopyTo(eventsOnly.AsSpan(36+size));
            var rows=new Dictionary<long,double>();
            foreach(var e in MgxcLayout.Inspect(eventsOnly).Events)
                if(MainMotion813(e))rows[e.Values[1].Integer!.Value]=e.Values[2].Real!.Value;
            return rows.OrderBy(pair=>pair.Key).Select(pair=>(pair.Key,pair.Value)).ToArray();
        }
        return [];
    }

    static byte[] ReplaceCore(byte[] work,(long Tick,double Bpm)[] tempos,(int Bar,int Top,int Bottom)[] meters,
        (long Tick,double Ratio)[]? motion){
        if(!MargreteBinary.IsBinary(work))throw new InvalidDataException("二进制时间表仅支持 MGXC 4。");
        if(tempos.Length==0||tempos[0].Tick!=0||meters.Length==0||meters[0].Bar!=0)
            throw new InvalidDataException("起始 BPM 和拍号必须位于谱面起点。");
        long tick=-1;
        foreach(var t in tempos){
            if(t.Tick<=tick||t.Tick>DeskMotion.Limit||!double.IsFinite(t.Bpm)||t.Bpm<=0)
                throw new InvalidDataException("BPM 必须为正数，位置须在画布范围内并严格递增。");
            tick=t.Tick;
        }
        int bar=-1;
        foreach(var m in meters){
            if(m.Bar<=bar||m.Top is <1 or >4096||m.Bottom is <1 or >64)
                throw new InvalidDataException("拍号小节须严格递增，分子范围为 1–4096，分母范围为 1–64。");
            bar=m.Bar;
        }
        var result=Rewrite(work,tempos,meters,motion);
        var prepared=MargreteBinary.Prepare(result);
        var layout=MgxcLayout.Inspect(prepared);
        layout.ValidateBindings();
        if(motion!=null&&(layout.Events.Count(e=>e.Tag=="bpm ")!=1||
            layout.Metadata.SingleOrDefault(m=>m.Tag=="mbpm")?.Field.Real!=tempos[0].Bpm||
            !layout.Events.Where(MainMotion813).Select(e=>(e.Values[1].Integer!.Value,e.Values[2].Real!.Value)).SequenceEqual(motion)))
            throw new InvalidDataException("MGXC 回读的音乐基准 BPM 或主轴滚速与编辑结果不一致。");
        // The preview parser requires a physical note. Empty copies can still
        // be read back from the binary records without fabricating a note.
        var time=layout.Notes.Count==0
            ?new M11.Timing(
                layout.Events.Where(e=>e.Tag=="beat").Select(e=>new M11.Meter(e.Values[0].Integer!.Value,
                    (int)e.Values[1].Integer!.Value,(int)e.Values[2].Integer!.Value)),
                layout.Events.Where(e=>e.Tag=="bpm ").Select(e=>new M11.Tempo(e.Values[0].Integer!.Value,e.Values[1].Real!.Value)))
            :M11.Chart.Parse(prepared).Time;
        if(!time.Tempos.Select(t=>(t.Tick,t.Value)).SequenceEqual(tempos)||
            !time.Measures.Select(m=>(m.Bar,m.Top,m.Bottom)).SequenceEqual(meters.Select(m=>((long)m.Bar,m.Top,m.Bottom))))
            throw new InvalidDataException("MGXC 回读的 BPM 或拍号与编辑结果不一致。");
        _=new PreviewTiming(time);
        return result;
    }

    static byte[] Rewrite(byte[] work,(long Tick,double Bpm)[] tempos,(int Bar,int Top,int Bottom)[] meters,
        (long Tick,double Ratio)[]? motion){
        var layout=MgxcLayout.Inspect(MargreteBinary.Prepare(work));
        var chunk=layout.Chunks.Single(c=>c.Tag=="evnt");
        var events=layout.Events;
        int end=chunk.Offset+8+chunk.Length;
        int lastBeat=-1,lastBpm=-1,lastMotion=-1;
        var priorMotion=motion==null?null:new Dictionary<long,IReadOnlyList<Scalar>>();
        double? initial=null;
        long count=(long)tempos.Length+meters.Length+(motion?.Length??0);
        for(int i=0;i<events.Count;i++){
            var e=events[i];
            if(e.Tag=="beat")lastBeat=i;
            else if(e.Tag=="bpm "){
                lastBpm=i;
                if(e.Values[0].Integer==0)initial=e.Values[1].Real;
            }else if(priorMotion!=null&&MainMotion813(e)){
                lastMotion=i;
                priorMotion[e.Values[1].Integer!.Value]=e.Values;
            }else count++;
        }
        if(count>500_000)throw new InvalidDataException("替换后 MGXC 事件总数超过 50 万。");
        using var data=new MemoryStream();
        using var writer=new BinaryWriter(data);
        // Keep the original integer width and reserved words on retained
        // records. New large positions use signed 32-bit type 2.
        void Integer(int value,Scalar? old){
            if(value>short.MaxValue||old?.Type==2){
                writer.Write((ushort)2);
                writer.Write(old?.Type==2?old.Inline:(ushort)0);
                writer.Write(value);
            }else{
                writer.Write((ushort)1);
                writer.Write((short)value);
            }
        }
        int mi=0,ti=0,ri=0;
        void Beats(ChartEvent? at,bool last){
            long? key=at?.Values[0].Integer;
            while(mi<meters.Length&&(last||meters[mi].Bar<=key)){
                var m=meters[mi++];
                var old=m.Bar==key?at?.Values:null;
                writer.Write("beat"u8);
                Integer(m.Bar,old?[0]);Integer(m.Top,old?[1]);Integer(m.Bottom,old?[2]);
                writer.Write(0);
            }
        }
        void Bpms(ChartEvent? at,bool last){
            long? key=at?.Values[0].Integer;
            while(ti<tempos.Length&&(last||tempos[ti].Tick<=key)){
                var t=tempos[ti++];
                var old=t.Tick==key?at?.Values:null;
                writer.Write("bpm "u8);
                Integer((int)t.Tick,old?[0]);
                writer.Write((ushort)3);writer.Write(old?[1].Inline??(ushort)0);writer.Write(t.Bpm);
                writer.Write(0);
            }
        }
        void Motions(long through){
            while(motion!=null&&ri<motion.Length&&motion[ri].Tick<=through){
                var r=motion[ri++];
                var old=priorMotion!.GetValueOrDefault(r.Tick);
                writer.Write("til "u8);
                Integer(0,old?[0]);Integer((int)r.Tick,old?[1]);
                writer.Write((ushort)3);writer.Write(old?[2].Inline??(ushort)0);writer.Write(r.Ratio);
                writer.Write(0);
            }
        }
        if(lastBeat<0)Beats(null,true);
        if(lastBeat<0&&lastBpm<0)Bpms(null,true);
        for(int i=0;i<events.Count;i++){
            var e=events[i];
            if(e.Tag=="beat"){
                Beats(e,i==lastBeat);
                if(i==lastBeat&&lastBpm<0)Bpms(null,true);
            }else if(e.Tag=="bpm ")Bpms(e,i==lastBpm);
            else if(motion!=null&&MainMotion813(e))Motions(i==lastMotion?long.MaxValue:e.Values[1].Integer!.Value);
            else{
                int next=i+1<events.Count?events[i+1].Offset:end;
                writer.Write(work,e.Offset,next-e.Offset);
            }
        }
        if(lastMotion<0&&motion!=null)Motions(long.MaxValue);
        writer.Flush();
        int size=checked((int)data.Length);
        int delta=size-chunk.Length;
        int length=checked(work.Length+delta);
        if(length>LedgerSize.Limit)throw new InvalidDataException("替换时间表后超出谱面大小上限。");
        var bytes=new byte[length];
        work.AsSpan(0,chunk.Offset+8).CopyTo(bytes);
        data.GetBuffer().AsSpan(0,size).CopyTo(bytes.AsSpan(chunk.Offset+8));
        work.AsSpan(end).CopyTo(bytes.AsSpan(end+delta));
        WriteInt32LittleEndian(bytes.AsSpan(4),length-8);
        WriteInt32LittleEndian(bytes.AsSpan(chunk.Offset+4),size);

        // mbpm is the fallback at tick zero when no opening event exists.
        // Only a fixed clock overrides an independently chosen main BPM.
        var main=layout.Metadata.Where(m=>m.Tag=="mbpm").ToArray();
        if(main.Length>1||main.Length==1&&main[0].Field.Type!=3)
            throw new InvalidDataException("MGXC 主 BPM 字段重复或类型不受支持。");
        if(main.Length==1&&(motion!=null||initial==null||main[0].Field.Real==initial)){
            int p=main[0].Field.Offset+4;
            WriteDoubleLittleEndian(bytes.AsSpan(p>=end?p+delta:p),tempos[0].Bpm);
        }else if(main.Length==0&&motion!=null){
            if(length>LedgerSize.Limit-16)throw new InvalidDataException("添加主 BPM 后超出谱面大小上限。");
            var meta=layout.Chunks.Single(c=>c.Tag=="meta");
            int start=meta.Offset>=end?meta.Offset+delta:meta.Offset;
            int p=start+meta.Length; // before the existing 8-byte terminator
            Array.Resize(ref bytes,length+16);
            bytes.AsSpan(p,length-p).CopyTo(bytes.AsSpan(p+16));
            "mbpm"u8.CopyTo(bytes.AsSpan(p));
            WriteInt32LittleEndian(bytes.AsSpan(p+4),3);
            WriteDoubleLittleEndian(bytes.AsSpan(p+8),tempos[0].Bpm);
            WriteInt32LittleEndian(bytes.AsSpan(start+4),meta.Length+16);
            WriteInt32LittleEndian(bytes.AsSpan(4),bytes.Length-8);
        }
        return bytes;
    }
}
