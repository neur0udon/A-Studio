using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using CoreText=Chuni.Core.Text;
using CoreBinary=Chuni.Core.Binary;
namespace AStudio;

// The short disk key is only a locator. Both the immutable origin and its
// complete SHA-256 are checked before attaching any journal to a document.
internal static partial class DeskSeeds
{
    internal sealed record SourcePlan(string Id,string Hash,string Layout,int Bytes,int Objects,
        int Editable,long First,long Last,int ShortRows,string? AppendBlock,string Fixed);
    sealed record Copy(SourcePlan Plan,byte[] Source);
    static readonly ConcurrentDictionary<string,Copy> Copies=new(StringComparer.Ordinal);

    internal static bool IsCopy(string id)=>id is {Length:22} && id[0] is 'B' or 'T' or 'G' &&
        id[1]=='-' && id.AsSpan(2).IndexOfAnyExcept("0123456789abcdef")<0;
    internal static string DisplayCopy(string id)=>id[..1]+"  ·  "+id[2..12];
    internal static string FormatOf(string id)=>id[0] switch{'B'=>"MGXC / 4",'T'=>"MGCF0 / 11 列",_=>"MGCF0 / 10 列"};
    internal static bool V2Header(ReadOnlySpan<byte> data){
        // Match the two physical lines, allowing the same UTF-8 BOM and
        // independent endings already parsed by both text readers.
        static bool Line(ref ReadOnlySpan<byte> tail,ReadOnlySpan<byte> token){
            if(!tail.StartsWith(token))return false;
            tail=tail[token.Length..];
            if(tail.IsEmpty||tail[0] is not (10 or 13))return false;
            tail=tail[(tail.StartsWith("\r\n"u8)?2:1)..];
            return true;
        }
        if(data.StartsWith("\uFEFF"u8))data=data[3..];
        return Line(ref data,"MGCF0"u8)&&Line(ref data,"VERSION\t2"u8);
    }
    static string MakeKey(string layout,string hash)=>layout+"-"+hash[..20];
    static Copy Registered(string id)=>Copies.TryGetValue(id,out var active)?active:
        throw new InvalidDataException("请先核对这份谱面的起始副本");
    internal static string? KnownOrigin(string layout,string hash){
        if(layout is not ("B" or "T" or "G"))return null;
        if(LabFiles.SeedHash(layout)==hash)return layout;
        return Samples.FirstOrDefault(x=>x.Id[..1]==layout&&x.Hash==hash)?.Id;
    }
    internal static string TrackOf(string layout,string hash){
        var sample=KnownOrigin(layout,hash);
        if(sample!=null)return sample;
        if(layout is "B" or "T" or "G"){
            var key=MakeKey(layout,hash);
            if(Copies.TryGetValue(key,out var copy)&&copy.Plan.Hash==hash)return key;
        }
        return layout;
    }
    internal static void Install(SourcePlan plan,byte[] input){
        if(plan.Hash!=LabFiles.Digest(input)||plan.Id!=MakeKey(plan.Layout,plan.Hash)||!IsCopy(plan.Id))
            throw new InvalidDataException("来源与准备登记的副本不同");
        var claimed=Copies.GetOrAdd(plan.Id,_=>new(plan,input.ToArray()));
        if(claimed.Plan!=plan||!input.AsSpan().SequenceEqual(claimed.Source))
            throw new InvalidDataException("已有同名起点的内容不同，未覆盖");
    }
    internal static SourcePlan Examine(byte[] bytes){
        var plan=ExamineOrigin(bytes);
        if(plan.Objects==0)throw new InvalidDataException("空白稿请用「新建工程」新建，或带齐同名日志和 .origin 恢复。");
        return plan;
    }
    internal static SourcePlan ExamineOrigin(byte[] bytes){
        var doc=new Document(bytes);
        var f=doc.View;
        string layout=f.Layout,hash=doc.SourceHash;
        if(layout is not ("B" or "T" or "G"))
            throw new InvalidDataException("没有可辨别十列或十一列的短键，无法用单份谱面起稿。请保留配套日志。");
        if(!doc.Snapshot(f.Key).AsSpan().SequenceEqual(bytes)||hash!=LabFiles.Digest(bytes))
            throw new InvalidDataException("原始字节无法无损重建");
        string id=KnownOrigin(layout,hash)??MakeKey(layout,hash);
        var editable=f.Items.Where(i=>i.Reference!=null).Select(i=>i.Tick).ToArray();
        return new(id,hash,layout,bytes.Length,f.Items.Length,editable.Length,
            editable.Length==0?0:editable.Min(),editable.Length==0?0:editable.Max(),
            f.ShortRows,f.AppendBlock,Protected(bytes,f,layout));
    }
    // Guard all opaque bytes, timing, bound records, ambiguous overlaps and
    // protected short rows independently of the command log. A short record
    // can disappear only through the normal journal / replay checks.
    static string Protected(byte[] bytes,Frame f,string layout){
        if(f.Layout!=layout&&!(f.Layout=="V2"&&layout is "T" or "G"))
            throw new InvalidDataException("副本格式或短键列数发生变化");
        using var check=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Keep(ReadOnlySpan<byte> piece){
            Span<byte> length=stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length,piece.Length);
            check.AppendData(length);check.AppendData(piece);
        }
        var data=bytes.AsSpan();
        int index=0;
        if(layout=="B"){
            var b=CoreBinary.MgxcLayout.Inspect(bytes);
            if(b.Marker!=4)throw new InvalidDataException("只接受 MGXC 标记 4");
            b.ValidateBindings();
            var notes=b.Chunks.Single(c=>c.Tag=="dat2");
            int start=notes.Offset+8;
            Keep(data[..4]);Keep(data[8..(start-4)]);
            foreach(var n in b.Notes){
                if(n.Offset!=start)throw new InvalidDataException("物件偏移不连续");
                if(f.Items[index++].Reference==null)Keep(data.Slice(n.Offset,n.Size));
                start+=n.Size;
            }
            if(start!=notes.Offset+notes.Length+8)throw new InvalidDataException("物件块长度无效");
            Keep(data[start..]);
        }else{
            if(!V2Header(data))throw new InvalidDataException("需要完整的 MGCF0 VERSION 2 文件头");
            var text=CoreText.MgcfDocument.Parse(bytes);
            var rows=text.Rows;
            int start=text.HasBom?3:0;
            Keep(data[..start]);
            for(int i=0;i<rows.Count;i++){
                var row=rows[i];
                int end=i+1<rows.Count?rows[i+1].ByteOffset:data.Length;
                int size=end-start;
                if(start!=row.ByteOffset||size<=0||end>data.Length)throw new InvalidDataException("文本物理行偏移不符");
                if(row.Note==null||f.Items[index++].Reference==null)Keep(data.Slice(start,size));
                start=end;
            }
            if(start!=bytes.Length)throw new InvalidDataException("文本长度与回读不符");
        }
        if(index!=f.Items.Length)throw new InvalidDataException("物件数量不符");
        return Convert.ToHexStringLower(check.GetHashAndReset());
    }
    static void VerifyCopy(string id,byte[] bytes)=>CheckProtected(Registered(id).Plan,bytes);
    internal static void CheckProtected(SourcePlan p,byte[] bytes){
        if(p.Fixed!=Protected(bytes,new Document(bytes).View,p.Layout))
            throw new InvalidDataException("原始头、事件、非短键或受保护行发生变化，已阻止写入");
    }
}
