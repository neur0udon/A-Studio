using System.Security.Cryptography;
using M11;
using static System.Buffers.Binary.BinaryPrimitives;

namespace AStudio;

// An MGXC/4 row is a value. Unknown flags, signed-looking fields and the
// Crush interval are copied exactly. The original byte array is never edited.
internal readonly record struct MargreteRow(byte Kind,byte Phase,byte Direction,byte Modifier,
    byte Variation,byte Flags,byte Width,byte X,uint Height,uint Tick,uint Axis,uint? Interval) {
    internal int Size=>Kind==10&&Phase==1?24:20;
    internal static MargreteRow Read(ReadOnlySpan<byte> s){
        if(s.Length<20||s[0] is <1 or >10||s[1]>6)throw new InvalidDataException("MGXC 音符记录头或长度无效。");
        bool extra=s[0]==10&&s[1]==1;
        if(extra&&s.Length<24)throw new InvalidDataException("Crush 缺少判定间隔。");
        return new(s[0],s[1],s[2],s[3],s[4],s[5],s[6],s[7],ReadUInt32LittleEndian(s[8..]),
            ReadUInt32LittleEndian(s[12..]),ReadUInt32LittleEndian(s[16..]),extra?ReadUInt32LittleEndian(s[20..]):null);
    }
    internal void Write(Span<byte> dest){
        if((Size==24)!=Interval.HasValue)throw new InvalidDataException("Crush 判定间隔与记录类型不符。");
        dest[0]=Kind;dest[1]=Phase;dest[2]=Direction;dest[3]=Modifier;
        dest[4]=Variation;dest[5]=Flags;dest[6]=Width;dest[7]=X;
        WriteUInt32LittleEndian(dest[8..],Height);
        WriteUInt32LittleEndian(dest[12..],Tick);
        WriteUInt32LittleEndian(dest[16..],Axis);
        if(Interval is {} period)WriteUInt32LittleEndian(dest[20..],period);
    }
}

internal sealed partial class MargreteBinary {
    readonly byte[] raw;
    readonly int metaStart,metaSize,dataStart,dataSize,markerStart,editableStart;
    internal readonly MargreteRow[] Rows;
    internal bool Projected=>markerStart!=0;
    internal bool EditableOrigin=>editableStart!=0;
    internal static bool IsBinary(ReadOnlySpan<byte> b)=>b.Length>=12&&b.StartsWith("MGXC"u8)&&ReadUInt32LittleEndian(b[8..])==4;
    static void Check(bool ok,string error="MGXC 块顺序、长度或互通标记无效。"){
        if(!ok)throw new InvalidDataException(error);
    }
    internal static (bool Projected,bool Editable) TagsR8(byte[] bytes){
        if(!IsBinary(bytes))return default;
        var b=new MargreteBinary(bytes,true);
        return (b.Projected,b.EditableOrigin);
    }
    internal MargreteBinary(byte[] source):this(source,false){}
    MargreteBinary(byte[] source,bool headersOnly){
        raw=source;
        Check(IsBinary(raw)&&raw.Length<=LedgerSize.Limit&&ReadInt32LittleEndian(raw.AsSpan(4))==raw.Length-8);
        bool events=false;
        int count=0;
        for(int p=12;p<raw.Length;){
            Check(raw.Length-p>=8&&++count<=65536);
            int n=ReadInt32LittleEndian(raw.AsSpan(p+4));
            Check(n>=0&&n<=raw.Length-p-8);
            var tag=raw.AsSpan(p,4);
            if(tag.SequenceEqual("meta"u8)){Check(metaStart==0&&n>=8);metaStart=p+8;metaSize=n;}
            if(tag.SequenceEqual("evnt"u8)){Check(!events);events=true;}
            if(tag.SequenceEqual("dat2"u8)){Check(dataStart==0);dataStart=p+8;dataSize=n;}
            if(tag.SequenceEqual("A8HS"u8)){Check(markerStart==0&&p+8+n==raw.Length&&n>=40);markerStart=p;}
            if(tag.SequenceEqual("A8ID"u8)){
                Check(editableStart==0&&n==36&&ReadInt32LittleEndian(raw.AsSpan(p+8))==1&&
                    (p+44==raw.Length||raw.AsSpan(p+44).StartsWith("A8HS"u8)),"可编辑副本的起点标记损坏。");
                editableStart=p;
            }
            p+=8+n;
        }
        Check(events&&metaStart!=0&&dataStart!=0);
        if(headersOnly){Rows=[];return;}
        var items=new List<MargreteRow>(Math.Min(1_000_000,dataSize/20));
        for(int pos=dataStart,end=pos+dataSize;pos<end;){
            Check(items.Count<1_000_000,"MGXC 音符条数超过上限。");
            var row=MargreteRow.Read(raw.AsSpan(pos,end-pos));
            if(row.Phase==6&&row.Kind is not (6 or 8 or 9))
                throw new InvalidDataException($"{row.Tick} t 的关尾记录无效。仅 Slide、Air Hold、Air Slide 支持关尾。");
            items.Add(row);pos+=row.Size;
        }
        Rows=items.ToArray();
    }
    internal byte[] WithOriginR8(string digest){
        Check(!EditableOrigin&&!Projected&&raw.Length<=LedgerSize.Limit-44);
        byte[] target=new byte[raw.Length+44];
        raw.CopyTo(target,0);
        var tag=target.AsSpan(raw.Length);
        "A8ID"u8.CopyTo(tag);
        WriteInt32LittleEndian(tag[4..],36);
        WriteInt32LittleEndian(tag[8..],1);
        Convert.FromHexString(digest).CopyTo(tag[12..]);
        WriteInt32LittleEndian(target.AsSpan(4),target.Length-8);
        return target;
    }
    internal byte[] WithoutOriginR8(){
        Check(!Projected);
        if(!EditableOrigin)return raw;
        var bytes=raw[..editableStart];
        WriteInt32LittleEndian(bytes.AsSpan(4),bytes.Length-8);
        return bytes;
    }
    internal byte[] Replace(IReadOnlyList<MargreteRow> notes){
        Check(!Projected,"请先还原 AIR 类型和尾判定。");
        Check(notes.Count<=1_000_000,"互通副本超过一百万条记录。");
        int size=notes.Sum(r=>r.Size);
        int length=checked(raw.Length-dataSize+size);
        Check(length<=LedgerSize.Limit,"互通副本超过文件大小上限。");
        var bytes=new byte[length];
        raw.AsSpan(0,dataStart).CopyTo(bytes);
        WriteInt32LittleEndian(bytes.AsSpan(4),length-8);
        WriteInt32LittleEndian(bytes.AsSpan(dataStart-4),size);
        int cursor=dataStart;
        foreach(var row in notes){row.Write(bytes.AsSpan(cursor,row.Size));cursor+=row.Size;}
        raw.AsSpan(dataStart+dataSize).CopyTo(bytes.AsSpan(cursor));
        return bytes;
    }

    // In this build a save after F5 can carry the previous export path length
    // in the high word of the meta terminator. Only that witnessed case is
    // handled. All other meta syntax is still checked by the two core readers.
    (int Offset,int Length) LastExport(){
        int p=metaStart,end=p+metaSize-8;
        (int Offset,int Length) last=default;
        while(p<end){
            Check(end-p>=8);
            int type=ReadUInt16LittleEndian(raw.AsSpan(p+4));
            int extra=type switch{1=>0,2=>4,3=>8,4=>ReadUInt16LittleEndian(raw.AsSpan(p+6)),
                _=>throw new InvalidDataException("未知的 MGXC 元信息类型。")};
            Check(extra<=end-p-8);
            if(raw.AsSpan(p,4).SequenceEqual("LXFN"u8)){
                Check(last.Offset==0&&type==4);
                last=(p,extra);
            }
            p+=8+extra;
        }
        Check(p==end&&raw.AsSpan(end,6).IndexOfAnyExcept((byte)0)<0);
        return last;
    }
    ushort MetaWord()=>ReadUInt16LittleEndian(raw.AsSpan(metaStart+metaSize-2));

    internal byte[] WithoutLastExport(out bool changed){
        Check(!Projected);
        var (off,n)=LastExport();
        changed=n>0;
        if(!changed)return raw;
        var output=new byte[raw.Length-n];
        raw.AsSpan(0,off+8).CopyTo(output);
        raw.AsSpan(off+8+n).CopyTo(output.AsSpan(off+8));
        WriteInt32LittleEndian(output.AsSpan(4),output.Length-8);
        WriteInt32LittleEndian(output.AsSpan(metaStart-4),metaSize-n);
        output.AsSpan(off+6,2).Clear();
        output.AsSpan(metaStart+metaSize-n-2,2).Clear();
        return output;
    }

    // The historical parser has no type 8 or phase 6. Only its private project
    // copy is projected. The extension is covered by the project's fixed-byte
    // digest. Version 1 covers AIR chains only. Version 2 includes all Slide
    // records so their terminal flags stay bound to the correct full chains,
    // even as editable short notes before and between them change.
    static bool Tracked(MargreteRow row,ushort version)=>
        row.Kind is 8 or 9||version==2&&row.Kind==6;
    static byte[] Seal(ReadOnlySpan<byte> fields,IEnumerable<MargreteRow> rows){
        ushort version=ReadUInt16LittleEndian(fields);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(fields);
        Span<byte> scratch=stackalloc byte[20];
        foreach(var r in rows)if(Tracked(r,version)){
            r.Write(scratch);hash.AppendData(scratch);
        }
        return hash.GetHashAndReset();
    }
    void CheckChains(){
        int active=0;
        uint previous=0;
        foreach(var r in Rows){
            if(r.Kind is not (5 or 6 or 8 or 9 or 10)){Check(active==0,"长线没有结束，或夹入了其他音符。");continue;}
            if(active==0){Check(r.Phase==1,"长线缺少起点。");active=r.Kind;}
            else {
                Check(r.Kind==active&&r.Phase is >=2 and <=6&&r.Tick>=previous,
                    "长线节点类型不连续，或时间倒序。");
                if(r.Phase is 5 or 6)active=0;
            }
            previous=r.Tick;
        }
        Check(active==0,"长线没有结束。");
    }
    internal static byte[] Prepare(byte[] input){
        if(!IsBinary(input))return input;
        var b=new MargreteBinary(input);
        if(b.Projected){
            _=b.Restore(out _);
            return input;
        }
        b.CheckChains();
        ushort word=b.MetaWord();
        if(word==0&&!b.Rows.Any(r=>r.Kind==8||r.Phase==6))return input;
        if(word!=0)Check(b.LastExport().Length==word,"MGXC 元信息终止字与已知格式不符。");
        ushort version=b.Rows.Any(r=>r.Kind==6&&r.Phase==6)?(ushort)2:(ushort)1;
        var flags=new byte[b.Rows.Count(r=>Tracked(r,version))];
        int length=checked(input.Length+48+flags.Length);
        Check(length<=LedgerSize.Limit,"加上互通标记后超过文件大小上限。");
        var output=new byte[length];
        input.CopyTo(output,0);
        output.AsSpan(b.metaStart+b.metaSize-2,2).Clear();
        int offset=b.dataStart,index=0;
        foreach(var r in b.Rows){
            if(Tracked(r,version)){
                flags[index++]=(byte)((r.Kind==8?1:0)|(r.Phase==6?2:0));
                if(r.Kind==8)output[offset]=9;
                if(r.Phase==6)output[offset+1]=5;
            }
            offset+=r.Size;
        }
        WriteInt32LittleEndian(output.AsSpan(4),length-8);
        Span<byte> ext=output.AsSpan(input.Length);
        "A8HS"u8.CopyTo(ext);WriteInt32LittleEndian(ext[4..],ext.Length-8);
        WriteUInt16LittleEndian(ext[8..],version);WriteUInt16LittleEndian(ext[10..],word);
        WriteInt32LittleEndian(ext[12..],flags.Length);
        flags.CopyTo(ext[16..]);
        Seal(ext[8..^32],b.Rows).CopyTo(ext[^32..]);
        var round=new MargreteBinary(output).Restore(out _);
        Check(round.AsSpan().SequenceEqual(input),"长线互通副本无法逐字节还原。");
        return output;
    }
    internal byte[] Restore(out HashSet<int> holds){
        holds=[];
        if(!Projected)return raw;
        ReadOnlySpan<byte> ext=raw.AsSpan(markerStart);
        ushort version=ReadUInt16LittleEndian(ext[8..]);
        Check(version is 1 or 2&&MetaWord()==0);
        int count=ReadInt32LittleEndian(ext[12..]);
        Check(count==ext.Length-48&&count==Rows.Count(r=>Tracked(r,version)));
        ushort word=ReadUInt16LittleEndian(ext[10..]);
        Check(word==0||word==LastExport().Length);
        var output=raw[..markerStart];
        WriteInt32LittleEndian(output.AsSpan(4),output.Length-8);
        WriteUInt16LittleEndian(output.AsSpan(metaStart+metaSize-2),word);
        int pos=dataStart,k=0;
        for(int i=0;i<Rows.Length;i++){
            var r=Rows[i];Check(r.Kind!=8&&r.Phase!=6);
            if(Tracked(r,version)){
                int flag=ext[16+k++];Check(flag<4);
                if((flag&1)!=0){Check(r.Kind==9);output[pos]=8;holds.Add(i);}
                if((flag&2)!=0){Check(r.Phase==5);output[pos+1]=6;}
            }
            pos+=r.Size;
        }
        var b=new MargreteBinary(output);
        b.CheckChains();
        Check(Seal(ext[8..^32],b.Rows).AsSpan().SequenceEqual(ext[^32..]),
            "长线与原始类型、关尾记录不匹配。");
        return output;
    }

    // M11 keeps time-sorted nodes and independently sorted spans. Correct
    // both views before rendering, hit feedback or the Combo timeline reads them.
    internal static HashSet<int>? Preview(byte[] input,Chart chart){
        if(!IsBinary(input)||input.AsSpan().IndexOf("A8HS"u8)<0)return null;
        var project=new MargreteBinary(input);
        if(!project.Projected)return null;
        var actual=new MargreteBinary(project.Restore(out var holds)).Rows;
        Check(actual.Length==chart.Physical.Length);
        var soft=new Dictionary<(Node Start,Node End),int>();
        var changed=new List<int>();
        var ordered=Enumerable.Range(0,chart.Physical.Length).OrderBy(i=>chart.Physical[i].Tick).ToArray();
        for(int i=0;i<actual.Length;i++)if(actual[i].Phase==6){
            int prev=i-1;
            while(prev>=0&&actual[prev].Phase==4)prev--;
            Check(prev>=0&&chart.Physical[i].Role=="EN");
            var pair=(chart.Physical[prev],chart.Physical[i]);
            soft[pair]=soft.GetValueOrDefault(pair)+1;
            changed.Add(i);
        }
        for(int i=0;i<chart.Spans.Length;i++){
            var edge=chart.Spans[i];var pair=(edge.Start,edge.End);
            if(soft.GetValueOrDefault(pair)==0)continue;
            soft[pair]--;
            chart.Spans[i]=edge with{End=edge.End with{Role="EX"}};
        }
        Check(soft.Values.All(n=>n==0),"关尾节点与实际线段不匹配。");
        foreach(int index in changed)chart.Physical[index]=chart.Physical[index] with{Role="EX"};
        for(int i=0;i<ordered.Length;i++)if(actual[ordered[i]].Phase==6){
            var n=chart.Nodes[i];var expected=chart.Physical[ordered[i]];
            Check(n with{Role="EX"}==expected,"关尾时序记录不一致。");
            chart.Nodes[i]=expected;
        }
        return holds;
    }
}
