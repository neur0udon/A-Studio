using System.Globalization;
using CoreText=Chuni.Core.Text;
using CoreBinary=Chuni.Core.Binary;

namespace AStudio;

internal static partial class DeskSeeds
{
    // An ordinary import continues to use the exact earlier fixed-row hash.
    // For a proven empty AS91 source, every note was authored in the journal.
    // A fresh parse of the *result* cannot confer native edit authority. Check
    // all its records and the immutable prefix separately, then let the caller
    // verify the source-bound revision chain and the complete output bytes.
    internal static void VerifyWorking(string track,byte[] bytes,Frame? context){
        if(!IsCopy(track)||context==null||!context.WorkingCopy){Verify(track,bytes);return;}
        var item=Registered(track);
        VerifySourceRows(item.Plan,item.Source,bytes,context);
    }
    internal static void VerifySourceRows(SourcePlan plan,byte[] seed,byte[] bytes,Frame? replay=null){
        if(replay!=null&&replay.Key.Hash!=LabFiles.Digest(bytes))
            throw new InvalidDataException("谱面与编辑记录不一致");
        if(plan.Objects!=0||!BlankSeed.TryRead(seed,out var layout,out _)){
            // A raw reparse locks every overlap. Use the frame obtained by replay
            // against the verified origin to distinguish new stacks from locked rows.
            if(replay is {WorkingCopy:true}){
                if(plan.Hash!=LabFiles.Digest(seed)||plan.Fixed!=Protected(bytes,replay,plan.Layout))
                    throw new InvalidDataException("来源、受保护物件或非零尾列发生变化");
            }else CheckProtected(plan,bytes);
            return;
        }
        static void Require(bool ok){
            if(!ok)throw new InvalidDataException("空白起稿的原始头、事件、记录属性或分层布局发生变化");
        }
        Require(layout==plan.Layout&&plan.Hash==LabFiles.Digest(seed)&&
                plan.Fixed==Protected(seed,new Document(seed).View,layout));
        var claims=new LaneClaims(replay?.WorkingCopy==true);
        static Variant Accept(Variant? kind)=>kind is {} value&&value!=Variant.Flick?value:
            throw new InvalidDataException("空白起稿不能产生此类物件或方向");
        if(layout=="B"){
            var b=CoreBinary.MgxcLayout.Inspect(bytes);
            b.ValidateBindings();
            // Only the container and dat2 byte counts vary before the payload.
            Require(b.Marker==4&&b.MatchesRebuild(bytes)&&
                    bytes.Length==seed.Length+20L*b.Notes.Count&&
                    bytes.AsSpan(0,4).SequenceEqual(seed.AsSpan(0,4))&&
                    bytes.AsSpan(8,seed.Length-12).SequenceEqual(seed.AsSpan(8,seed.Length-12))&&
                    b.Chunks[^1].Tag=="dat2"&&b.Chunks[^1].Offset==seed.Length-8&&
                    b.Chunks[^1].Length==20L*b.Notes.Count);
            int offset=seed.Length;
            foreach(var n in b.Notes){
                Require(n.Offset==offset&&n.Phase==0&&n.Modifier==0&&n.Variation==0&&
                        n.Byte5==0&&n.HeightWord==80&&n.Axis==0&&n.Extra==null);
                var kind=Accept(Shape.Lookup(n.Kind,n.Direction));
                claims.Reserve(new Shape(kind,n.Tick,n.Byte7,n.Width));
                offset+=20;
            }
            Require(offset==bytes.Length);
        }else{
            var doc=CoreText.MgcfDocument.Parse(bytes);
            Require(bytes.AsSpan().StartsWith(seed)&&doc.Rebuild().AsSpan().SequenceEqual(bytes));
            static string N(long n)=>n.ToString(CultureInfo.InvariantCulture);
            int next=seed.Length;
            foreach(var r in doc.Rows){
                if(r.ByteOffset<seed.Length)continue;
                var n=r.Note??throw new InvalidDataException("空白起稿的记录区含未识别行");
                var kind=Accept(Shape.Lookup(n.Kind,n.Direction));
                var shape=new Shape(kind,n.Tick,n.X,n.Width);
                int columns=shape.IsNative||layout=="T"?11:10;
                string[] fields=[shape.Token,"N",shape.Dir,"N",N(n.Tick),N(n.X),N(n.Width),"8","0","0","0"];
                Require(r.ByteOffset==next&&r.Ending=="\n"&&n.Depth==0&&n.ParentLine==null&&
                        r.Fields.SequenceEqual(fields.Take(columns)));
                // Only the checked ASCII tokens above may occur. There are
                // columns-1 tab separators and one LF.
                next+=columns+r.Fields.Sum(f=>f.Length);
                claims.Reserve(shape);
            }
            Require(next==bytes.Length);
        }
    }
}
