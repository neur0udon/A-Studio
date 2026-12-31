using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Security.Cryptography;
using Row = AStudio.MargreteRow;
using Mgxc = Chuni.Core.Binary.MgxcLayout;

namespace AStudio;

internal sealed partial class PathBook {
    internal static byte[] NativeLayerR8(DeskSeeds.SourcePlan origin,InkPath[] paths){
        var blob=Seal(new(1,"AStudio.paths",origin.Id,origin.Hash,origin.Hash,paths,0,""));
        if(blob.Length>Capacity-4096)
            throw new InvalidDataException("可编辑线稿超出单次导入容量。取消转换可完整保留原谱。");
        _=Decode(blob,origin.Hash);
        return blob;
    }
}

// Optional editing import. A new, source-specific working origin holds the
// unchanged metadata and any protected notes. Only paths which can be written
// back with the very same records are offered as an editable layer.
internal sealed record EditableMargreteR8(DeskSeeds.SourcePlan Plan,byte[] Seed,byte[] Layer,
    string NativeHash,int Kept)
{
    sealed record Block(int Index,Row[] Rows,string? Mask){
        internal Row First=>Rows[0];
        internal bool Long=>Rows.Length>1;
    }
    static IEnumerable<Block> Blocks(Row[] rows,IReadOnlyDictionary<int,string> masks){
        for(int p=0;p<rows.Length;){
            int start=p;
            var r=rows[p++];
            if(r.Phase==1){
                while(p<rows.Length&&rows[p].Kind==r.Kind&&rows[p].Phase is 2 or 3 or 4)p++;
                if(p>=rows.Length||rows[p].Kind!=r.Kind||rows[p].Phase is not (5 or 6))
                    throw new InvalidDataException("长线记录不连续，未转换为线稿。");
                p++;
            }
            yield return new(start,rows[start..p],masks.GetValueOrDefault(start));
        }
    }
    static (uint Tick,int X,int W,uint Axis) Foot(Row r)=>(r.Tick,r.X,r.Width,r.Axis);
    static Dictionary<int,string> Masks(byte[] working)=>Mgxc.Inspect(working).ValidateBindings()
        .ToDictionary(v=>v.Target.StartRecordIndex,v=>v.Mask.Bits);
    static InkPath? Path(Block block,Guid id,bool ex){
        var rows=block.Rows;
        var h=block.First;
        if(rows.Any(n=>n.Width is <1 or >16||n.X+n.Width>16||n.Tick>DeskMotion.Limit||
            n.Flags!=0||n.Axis!=0||n.Phase==4||n.Height>80))return null;
        if(h.Kind is 1 or 2){
            if(h.Phase!=0||h.Height!=80||h.Modifier!=0||h.Variation!=0||Shape.Lookup(h.Kind,h.Direction)==null)return null;
            return new(id,"tap",h.Kind==2,[new(h.Tick,h.X,h.Width)]){
                TapEffectR8=h.Kind==2&&h.Direction!=2?h.Direction:null
            };
        }
        if(h.Kind==7){
            var pen=MargreteAirCode.FromBinary(h.Direction);
            if(pen==null||h.Modifier>1||h.Variation!=0||h.Phase!=0||h.Height!=80)return null;
            return new(id,pen,false,[new(h.Tick,h.X,h.Width)]){Inverted=h.Modifier==1};
        }
        if(!block.Long||rows.Any(n=>n.Direction!=0)||rows.Skip(1).Any(n=>n.Modifier!=0||n.Variation!=0))return null;
        if(h.Kind!=10&&h.Modifier!=0||h.Kind is not (6 or 10)&&h.Variation!=0||
            h.Kind is not (9 or 10)&&rows.Any(n=>n.Height!=80))return null;
        var nodes=rows.Select(r=>new PenNode(r.Tick,r.X,r.Width)).ToArray();
        if(h.Kind==5)return new(id,"hold",ex,nodes);
        if(h.Kind==6){
            if(h.Variation is not (0 or 35)||h.Variation==35&&block.Mask!=null)return null;
            for(int i=1;i<nodes.Length;i++)nodes[i]=nodes[i] with{
                Guide=rows[i].Phase is 3 or 6,HideLineR8=h.Variation==35||block.Mask?[i-1]=='1'
            };
            return new(id,"slide",ex,nodes);
        }
        if(h.Kind==10){
            for(int i=0;i<nodes.Length;i++)nodes[i]=nodes[i] with{
                Z=rows[i].Height==80?null:rows[i].Height/10d,NativeStepR8=rows[i].Phase==2
            };
            return new(id,"crush",false,nodes){CrushSpin=h.Modifier,CrushColor=h.Variation,CrushInterval=h.Interval};
        }
        long[] actions=rows.Where(n=>n.Phase is 2 or 5).Select(n=>(long)n.Tick).ToArray();
        if(h.Kind==8){
            if(rows.Any(n=>n.X!=h.X||n.Width!=h.Width||n.Phase==3))return null;
            return new(id,"airhold",false,[nodes[0],nodes[^1]]){Actions=actions};
        }
        if(h.Kind!=9)return null;
        for(int i=0;i<nodes.Length;i++){
            var r=rows[i];
            nodes[i]=PenNode.Line(r.Tick,r.X+r.Width*.5,r.Height/10d) with{NativeWidthR8=r.Width};
        }
        return new(id,"line",false,nodes){Actions=actions,ActionWidths81=actions.Length==0?null:
            rows.Where(r=>r.Phase is 2 or 5).Select(r=>(int)r.Width).ToArray()};
    }

    // Exact multiset of whole chains (not independent rows). Include the
    // attached AIR arrow and each mask so coincident passages cannot swap tails.
    static IEnumerable<string> Proof(Row[] rows,Dictionary<int,string> masks){
        Row? previous=null;
        foreach(var group in Blocks(rows,masks)){
            var head=group.First;
            bool paired=previous is {} a&&head.Kind is 8 or 9&&Foot(head)==Foot(a);
            if(previous is {} free&&!paired)yield return Token([free],null,null);
            previous=null;
            if(head.Kind==7)previous=head;
            else yield return Token(group.Rows,group.Mask,paired?rows[group.Index-1]:null);
        }
        if(previous is {} last)yield return Token([last],null,null);
    }
    static string Token(Row[] rows,string? mask,Row? arrow){
        byte[] buffer=new byte[rows.Sum(r=>r.Size)+(arrow!=null?20:0)];
        int start=0;
        if(arrow is {} a){a.Write(buffer);start=20;}
        foreach(var row in rows){row.Write(buffer.AsSpan(start));start+=row.Size;}
        return Convert.ToBase64String(buffer)+"."+mask;
    }
    static void Verify(Block[] blocks,MargreteBinary source,Dictionary<int,string> masks,
        byte[] seed,InkPath[] paths){
        var rebuilt=MargreteExchange.Create(new Document(seed),paths,ImmutableSortedDictionary<int,RowStyleR7>.Empty);
        if(rebuilt.File==null)
            throw new InvalidDataException("此谱暂不能无损转换。"+rebuilt.Details.FirstOrDefault()?.ToString()+" 取消转换可按原谱载入。");
        var decoded=new MargreteBinary(rebuilt.File);
        var proof=new Dictionary<string,int>(blocks.Length,StringComparer.Ordinal);
        foreach(var token in Proof(source.Rows,masks))proof[token]=proof.GetValueOrDefault(token)+1;
        foreach(var token in Proof(decoded.Rows,Masks(MargreteBinary.Prepare(rebuilt.File)))){
            if(!proof.TryGetValue(token,out int count))throw Mismatch();
            if(count==1)proof.Remove(token);else proof[token]=count-1;
        }
        if(proof.Count!=0||decoded.Rows.Length!=source.Rows.Length)throw Mismatch();
        static InvalidDataException Mismatch()=>new("转换会改变原有音符、段落或挂靠关系。取消转换可完整保留原谱。");
    }

    internal static EditableMargreteR8 ConvertCopy(byte[] input){
        if(!MargreteBinary.IsBinary(input))throw new InvalidDataException("仅支持 MGXC 4。");
        var source=new MargreteBinary(input);
        if(source.Projected||source.EditableOrigin)
            throw new InvalidDataException("这是工作台副本，请取消转换并使用配套工程文件。");
        var normal=MargreteBinary.Prepare(input);
        _=DeskSeeds.Examine(normal);
        var masks=Masks(normal);
        var blocks=Blocks(source.Rows,masks).ToArray();
        var extra=blocks.Where(g=>g.First.Kind==2).GroupBy(g=>Foot(g.First))
            .ToDictionary(g=>g.Key,g=>g.Count()==1?g.First():null);
        var heads=blocks.Where(g=>g.First.Kind is 5 or 6).Select(g=>Foot(g.First)).ToHashSet();
        var original=SHA256.HashData(input);
        var rawHash=Convert.ToHexStringLower(original);
        var moved=new Dictionary<int,InkPath>();
        var consumed=new HashSet<int>();
        foreach(var group in blocks){
            var h=group.First;
            if(h.Kind is not (1 or 2 or 5 or 6 or 7 or 8 or 9 or 10))continue;
            // A composite long head owns its ExTap. Never extract it as a second key.
            if(h.Kind==2&&heads.Contains(Foot(h)))continue;
            var id=original[..16];
            BinaryPrimitives.WriteInt32LittleEndian(id,group.Index+1);
            Block? ex=null;
            if(h.Kind is 5 or 6&&extra.TryGetValue(Foot(h),out ex)&&
                (ex?.First is not {Phase:0,Modifier:0,Variation:0,Flags:0,Height:80,Axis:0}||
                 Shape.Lookup(2,ex.First.Direction)==null))continue;
            if(h.Kind is 8 or 9&&(group.Index<1||source.Rows[group.Index-1].Kind!=7||
                Foot(source.Rows[group.Index-1])!=Foot(h)))continue;
            var path=Path(group,new Guid(id),ex!=null);
            if(path==null)continue;
            if(ex!=null&&ex.First.Direction!=2)path=path with{TapEffectR8=ex.First.Direction};
            try{path.Validate();}catch(InvalidDataException){continue;}
            moved.Add(group.Index,path);
            if(ex!=null)consumed.Add(ex.Index);
        }
        // Timing and metadata survive a completely empty native dat2 block.
        if(moved.Count==0)throw new InvalidDataException("没有可单独转换的线稿，请取消转换并按原谱载入。");
        var kept=new List<Row>();
        var keepMasks=new List<MargreteMaskR8>();
        int slide=0,skipped=0;
        foreach(var group in blocks){
            if(moved.ContainsKey(group.Index)||consumed.Contains(group.Index))continue;
            if(group.Long||group.First.Kind is 1 or 7)skipped++;
            if(group.First.Kind==6){
                if(group.Mask is {} mask)keepMasks.Add(new(slide,group.First,mask));
                slide++;
            }
            kept.AddRange(group.Rows);
        }
        var body=new MargreteBinary(source.Replace(kept));
        if(masks.Count!=0)body=new MargreteBinary(body.RewriteMetadata(keepMasks,false,true));
        var seed=MargreteBinary.Prepare(body.WithOriginR8(rawHash));
        var plan=DeskSeeds.ExamineOrigin(seed);
        var paths=moved.Values.OrderBy(p=>p.First).ThenBy(p=>p.Id).ToArray();
        var layer=PathBook.NativeLayerR8(plan,paths);
        Verify(blocks,source,masks,seed,paths);
        return new(plan,seed,layer,rawHash,skipped);
    }
}
