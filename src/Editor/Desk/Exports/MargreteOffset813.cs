using static System.Buffers.Binary.BinaryPrimitives;
namespace AStudio;

internal sealed partial class MargreteBinary {
    // wvof is a signed double in seconds. It already includes any lead-in.
    // Do not apply sofs, a bar duration, or the first BPM a second time.
    int OffsetPosition813(){
        int result=-1;
        foreach(var (p,n) in FieldsR8()){
            if(!raw.AsSpan(p,4).SequenceEqual("wvof"u8))continue;
            Check(result<0&&n==16&&ReadUInt16LittleEndian(raw.AsSpan(p+4))==3&&
                double.IsFinite(ReadDoubleLittleEndian(raw.AsSpan(p+8))),"谱面的 BGM 偏移重复或类型不正确。");
            result=p+8;
        }
        return result;
    }
    internal static double? NativeOffset813(byte[] chart){
        var source=new MargreteBinary(chart,true);
        int pos=source.OffsetPosition813();
        return pos<0?null:ReadDoubleLittleEndian(chart.AsSpan(pos));
    }
    internal static int DisplayOffset813(double seconds){
        Check(double.IsFinite(seconds)&&Math.Abs(seconds)<=3600,"谱面 Offset 超过 ±3600000 ms。");
        return checked((int)Math.Round(seconds*1000,MidpointRounding.AwayFromZero));
    }
    internal static byte[] OffsetCopy813(byte[] chart,int ms){
        Check(ms is >=-3600000 and <=3600000,"Offset 超出范围。");
        var source=new MargreteBinary(chart,true);
        Check(!source.Projected&&!source.EditableOrigin,"请先还原原生谱面再写入 Offset。");
        int pos=source.OffsetPosition813();
        byte[] result;
        if(pos>=0){
            // Re-exporting an untouched project must retain sub-ms precision.
            double prior=ReadDoubleLittleEndian(chart.AsSpan(pos));
            if(Math.Abs(prior)<=3600&&DisplayOffset813(prior)==ms)return chart;
            result=(byte[])chart.Clone();
        }else{
            if(ms==0)return chart;
            Check(chart.Length<=LedgerSize.Limit-16,"写入 Offset 后超出谱面大小上限。");
            int at=source.metaStart+source.metaSize-8;
            result=new byte[chart.Length+16];
            chart.AsSpan(0,at).CopyTo(result);
            "wvof"u8.CopyTo(result.AsSpan(at));
            WriteUInt16LittleEndian(result.AsSpan(at+4),3);
            chart.AsSpan(at).CopyTo(result.AsSpan(at+16));
            WriteInt32LittleEndian(result.AsSpan(4),result.Length-8);
            WriteInt32LittleEndian(result.AsSpan(source.metaStart-4),source.metaSize+16);
            pos=at+8;
        }
        WriteDoubleLittleEndian(result.AsSpan(pos),ms/1000d);
        Check(NativeOffset813(result)==ms/1000d,"Offset 写入后复核未通过。");
        return result;
    }
}
