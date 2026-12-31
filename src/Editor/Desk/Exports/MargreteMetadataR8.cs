using static System.Buffers.Binary.BinaryPrimitives;
using System.Text;

namespace AStudio;

internal readonly record struct MargreteMaskR8(int Index,MargreteRow Head,string Bits);

internal sealed partial class MargreteBinary {
    // meta's final eight bytes are a terminator, not an ordinary property.
    // Copy unrecognised fields verbatim. A mask binds to the Slide ordinal,
    // tick, left edge, width, axis and section count together.
    IEnumerable<(int Offset,int Size)> FieldsR8(){
        for(int p=metaStart,end=metaStart+metaSize-8;p<end;){
            Check(end-p>=8);
            int n=ReadUInt16LittleEndian(raw.AsSpan(p+4)) switch{
                1=>8,2=>12,3=>16,4=>8+ReadUInt16LittleEndian(raw.AsSpan(p+6)),
                _=>throw new InvalidDataException("未知的 MGXC 元信息类型。")
            };
            Check(n<=end-p);
            yield return (p,n);
            p+=n;
        }
    }
    internal bool HighPrecisionR8(){
        bool scale=false,bits=false;
        foreach(var (p,n) in FieldsR8()){
            var id=raw.AsSpan(p,4);
            if(id.SequenceEqual("HSCL"u8))scale=n==16&&ReadUInt16LittleEndian(raw.AsSpan(p+4))==3&&ReadDoubleLittleEndian(raw.AsSpan(p+8))==10d;
            if(id.SequenceEqual("xh32"u8))bits=n==8&&ReadUInt16LittleEndian(raw.AsSpan(p+6))==1;
        }
        return scale&&bits;
    }
    internal bool StudioBlankR8()=>!Projected&&!EditableOrigin&&raw.Length-dataSize<=1024&&BlankSeed.TryRead(Replace([]),out _,out _);
    internal byte[] ForExchange(List<MargreteMaskR8> masks){
        // Only the canonical, unmodified AS91 header lacks Margrete's height
        // scale. Without it the target multiplies every height by ten again.
        bool blank=StudioBlankR8();
        if(!blank&&masks.Count==0)return raw;
        return RewriteMetadata(masks,blank,false);
    }
    internal byte[] RewriteMetadata(IReadOnlyList<MargreteMaskR8> masks,bool blank,bool stripMasks){
        Check(!Projected);
        using var data=new MemoryStream();
        using var writer=new BinaryWriter(data,Encoding.UTF8,true);
        foreach(var (p,n) in FieldsR8()){
            if(stripMasks&&raw.AsSpan(p,4).SequenceEqual("xns1"u8))continue;
            writer.Write(raw,p,n);
        }
        void On(ReadOnlySpan<byte> tag){writer.Write(tag);writer.Write((ushort)1);writer.Write((ushort)1);}
        if(blank){
            On("xlng"u8);
            writer.Write("HSCL"u8);writer.Write((ushort)3);writer.Write((ushort)0);writer.Write(10d);
            On("xh32"u8);
        }
        foreach(var (index,head,bits) in masks){
            Check(head.Kind==6&&head.Phase==1&&bits.Length>0&&bits.Length<=ushort.MaxValue-24&&
                bits.AsSpan().IndexOfAnyExcept('0','1')<0,"分段中线数据无效。");
            writer.Write("xns1"u8);writer.Write((ushort)4);writer.Write((ushort)(24+bits.Length));
            writer.Write(index);writer.Write(head.Tick);writer.Write((int)head.X);writer.Write((int)head.Width);
            writer.Write(head.Axis);writer.Write(bits.Length);writer.Write(Encoding.ASCII.GetBytes(bits));
        }
        writer.Write(raw,metaStart+metaSize-8,8);
        writer.Flush();
        int size=checked((int)data.Length);
        int length=checked(raw.Length-metaSize+size);
        Check(length<=LedgerSize.Limit,"增加中线参数后超出谱面大小上限。");
        var bytes=new byte[length];
        raw.AsSpan(0,metaStart).CopyTo(bytes);
        data.GetBuffer().AsSpan(0,size).CopyTo(bytes.AsSpan(metaStart));
        raw.AsSpan(metaStart+metaSize).CopyTo(bytes.AsSpan(metaStart+size));
        WriteInt32LittleEndian(bytes.AsSpan(4),length-8);
        WriteInt32LittleEndian(bytes.AsSpan(metaStart-4),size);
        return bytes;
    }
}
