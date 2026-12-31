#nullable enable
using System.Collections.Immutable;
using System.Security.Cryptography;
using LegacyBin=Chuni.Core.Binary;
using LegacyText=Chuni.Core.Text;
namespace ShortLab.Core.Editing;

internal sealed record RevisionKey(Guid Document,int Revision,string Hash);
internal sealed record Captured(RevisionKey Key,ImmutableArray<byte> Bytes,
    ImmutableArray<Ref?> Notes,int UndoCount,int RedoCount);
internal sealed record Ref(Guid Document,int Revision,string Before,int Index,Shape Short);
internal sealed class Op
{
    private Op(Ref? target,Shape? after){Target=target;After=after;}
    internal Ref? Target {get;}
    internal Shape? After {get;}
    static Ref Existing(Ref? value)=>value??throw new ChartEditException("TARGET","missing target");
    static Shape Value(Shape? value)=>value??throw new ChartEditException("EMPTY","missing value");
    internal static Op Add(Shape n)=>new(null,Value(n));
    internal static Op Edit(Ref t,Shape n)=>new(Existing(t),Value(n));
    internal static Op Drop(Ref t)=>new(Existing(t),null);
    internal static bool TapSwap(Op[] list)=>list is [
        {Target:{Short:var before},After:null},{Target:null,After:{} after}]&&
        (before.Type==1&&after.Kind==Variant.ExUp||before.Type==2&&after.Kind==Variant.Tap)&&
        before.Tick==after.Tick&&before.X==after.X&&before.Width==after.Width;
}

internal sealed partial class ShortSession
{
    // An isolated per-document lab session. No production factory or UI integration.
    sealed record Image(MgcfEditor? T,MgxcEditor? B){
        internal Image Fork()=>new(T?.Fork(),B?.Fork());
        internal Slot[] Slots()=>T?.Slots()??B!.Slots();
        internal void Run(Op op,int appendColumns){
            if(T!=null)T.Change(op.Target?.Index,op.After,appendColumns);
            else B!.Change(op.Target?.Index,op.After);
        }
        internal Group Freeze(string before,string after)=>
            new(T?.Commands(),B?.Commands(),before,after);
        internal void Traverse(Group g,bool undo,int failAt){
            if(T!=null)T.Traverse(g.Text!,undo,failAt);
            else B!.Traverse(g.Binary!,undo,failAt);
        }
        internal byte[] Build()=>T?.BuildBytes()??B!.BuildBytes();
    }
    sealed record Group(IChartCommand<MgcfEditor.State>[]? Text,
        IChartCommand<MgxcEditor.State>[]? Binary,string Before,string After){
        internal int Count=>Text?.Length??Binary!.Length;
    }
    readonly Stack<Group> past=new(),future=new();
    readonly Guid document=Guid.NewGuid();
    readonly object gate=new();
    Image live;
    byte[] bytes;
    LegacyImage readback;
    internal int Revision {get;private set;}
    internal int Builds {get;private set;}
    internal int Reads {get;private set;}
    internal string Hash {get;private set;}
    internal int UndoCount{get{lock(gate)return past.Count;}}
    internal int RedoCount{get{lock(gate)return future.Count;}}
    internal int Count=>readback.Count;
    internal int FailAt {get;set;}
    internal static string Digest(byte[] data)=>Convert.ToHexStringLower(SHA256.HashData(data));
    internal byte[] Snapshot(){lock(gate)return (byte[])bytes.Clone();}
    RevisionKey Current=>new(document,Revision,Hash);
    void Check(RevisionKey key){
        if(key!=Current)throw new ChartEditException("STALE","revision or document changed");
    }
    // This is the only compound read. A reference and its bytes cannot straddle two commits.
    internal Captured Capture(){
        lock(gate){
            var slots=live.Slots();
            var overlap=LaneClaims.Protected(slots,originalLocks);
            var items=ImmutableArray.CreateBuilder<Ref?>(slots.Length);
            for(int i=0;i<slots.Length;i++){
                var item=slots[i].Short;
                items.Add(item==null||overlap[i]?null:new Ref(document,Revision,Hash,i,item));
            }
            return new(Current,ImmutableArray.CreateRange(bytes),items.MoveToImmutable(),past.Count,future.Count);
        }
    }
    internal void ApplyAt(RevisionKey key,params Op[] requested){lock(gate){Check(key);Apply(requested);}}
    internal void UndoAt(RevisionKey key){lock(gate){Check(key);Undo();}}
    internal void RedoAt(RevisionKey key){lock(gate){Check(key);Redo();}}
    readonly bool nativeLayers;
    readonly string? blankHash;
    readonly int startColumns;
    readonly HashSet<int>? originalLocks;
    internal ShortSession(byte[] source,bool working=false){
        bytes=(byte[])source.Clone();Hash=Digest(bytes);
        nativeLayers=AStudio.BlankSeed.TryRead(bytes,out _,out _)||
            Hash==AStudio.LabFiles.SeedHash("B")||Hash==AStudio.LabFiles.SeedHash("T")||
            Hash==AStudio.LabFiles.SeedHash("G");
        var detected=Chuni.Core.FormatDetector.Detect(bytes);
        if(detected.Mode==Chuni.Core.Access.Reject)throw new ChartEditException("FORMAT",detected.Code);
        if(bytes.AsSpan().StartsWith("MGXC"u8)){
            var b=MgxcEditor.Open(bytes);
            ProtectedChains.RequireClosed(b.Notes);
            live=new(null,b);
        }
        else{
            var t=MgcfEditor.Open(bytes);
            if(AStudio.BlankSeed.TryRead(bytes,out var starter,out _)&&starter is "T" or "G"){
                blankHash=Hash;startColumns=starter=="T"?11:10;
            }
            if(detected.Mode!=Chuni.Core.Access.InspectText || t.Rows.Any(r=>r.Kind==Text.RowKind.Opaque)
                || t.Rows.Count(r=>r.Kind==Text.RowKind.Section && r.Section==Text.Section.Notes)!=1
                || t.Rows.Count(r=>r.Kind==Text.RowKind.Version && r.Fields.Count==2 && r.Fields[1]=="2")!=1)
                throw new ChartEditException("FORMAT","MGCF0 VERSION 2 only");
            ProtectedChains.RequireClosed(t.Rows);
            live=new(t,null);
        }
        // Bind protection to the source, never to the order or count of an edited stack.
        if(working){
            var slots=live.Slots();
            var overlap=LaneClaims.Overlaps(slots);
            originalLocks=[];
            for(int i=0;i<slots.Length;i++){
                if(slots[i].Origin<=0)throw new InvalidDataException("缺少物件来源");
                if(overlap[i])originalLocks.Add(slots[i].Origin);
            }
        }
        readback=new(bytes,live.T!=null);
        if(!live.Build().AsSpan().SequenceEqual(bytes))throw new ChartEditException("UNSTABLE","non-identical baseline");
    }
    Ref? Resolve(Slot[] s,int i,bool[]? overlap=null){
        if(i<0 || i>=s.Length || s[i].Short is not Shape n || (overlap??LaneClaims.Protected(s,originalLocks))[i])return null;
        return new(document,Revision,Hash,i,n);
    }
    internal Ref? Find(int index){lock(gate)return Resolve(live.Slots(),index);}
    internal void Apply(params Op[] requested){
        lock(gate){
            if(requested is null)throw new ChartEditException("EMPTY","missing group");
            Op[] ops=[..requested];
            if(ops.Length==0)throw new ChartEditException("EMPTY","empty group");
            var slots=live.Slots();
            HashSet<int> seen=[];
            var overlap=LaneClaims.Protected(slots,originalLocks);
            var claims=new LaneClaims(originalLocks!=null);
            foreach(var op in ops){
                if(op==null)throw new ChartEditException("EMPTY","missing operation");
                if(op.Target is Ref t){
                    if(!seen.Add(t.Index) || Resolve(slots,t.Index,overlap)!=t)throw new ChartEditException("TARGET","stale, attached or duplicate");
                    if(op.After is Shape v && (v.Type!=t.Short.Type || v==t.Short))throw new ChartEditException("KIND","type change or no-op");
                }else if(op.After==null)throw new ChartEditException("EMPTY","no change");
                if(op.After is Shape n){
                    if(n.IsNative&&!nativeLayers)throw LaneClaims.LayerDenied();
                    claims.Reserve(n);
                }
            }
            for(int i=0;i<slots.Length;i++){
                if(seen.Contains(i))continue;
                var s=slots[i];
                claims.Check(s.Tick,s.X,s.Width,kind:overlap[i]&&!(nativeLayers&&s.GroundChain)?null:s.ClaimKind);
            }
            int columns=0;
            // A paired swap is already fully resolved against the current
            // image. For an exact blank origin the template is pinned even
            // if its sole e row is the row being replaced.
            if(live.T!=null&&nativeLayers&&originalLocks!=null&&startColumns is 10 or 11&&Op.TapSwap(ops))
                columns=startColumns;
            else if(live.T!=null && ops.Any(o=>o.Target==null))
                columns=(slots.Length==0&&Hash==blankHash||
                    startColumns!=0&&slots.Length>0&&slots.All(s=>s.Short?.IsNative==true))?startColumns:
                    live.T.AppendColumns(slots,overlap,ops.Where(o=>o.After==null).Select(o=>o.Target!.Index).ToHashSet());
            // Indexes refer to the pre-transaction image; remove from the end, append in request order.
            var sorted=ops.OrderByDescending(o=>o.Target?.Index??-1).ToArray();
            var next=live.Fork();int done=0;
            foreach(var op in sorted){
                next.Run(op,columns);
                if(++done==FailAt)throw new ChartEditException("INJECTED","discard the whole candidate");
            }
            next.T?.CheckBoundaries();
            var data=Review(next);
            readback.Expect(data.view,ops,startColumns);
            var group=next.Freeze(Hash,data.hash);
            if(group.Count!=ops.Length||data.hash==Hash)throw new ChartEditException("HISTORY","operation count or effect");
            VerifyResult(data.hash,next,data.view,past.Count+1,0,data.raw.Length);
            past.Push(group);
            future.Clear();Install(next,data);
        }
    }
    (byte[] raw,LegacyImage view,string hash) Review(Image next){
        Builds++;var data=next.Build();
        Reads++;return(data,new LegacyImage(data,next.T!=null),Digest(data));
    }
    void Install(Image editor,(byte[] raw,LegacyImage view,string hash) data){
        live=editor;bytes=data.raw;readback=data.view;Hash=data.hash;Revision++;
    }
    internal void Undo()=>Walk(past,future,true);
    internal void Redo()=>Walk(future,past,false);
    void Walk(Stack<Group> from,Stack<Group> to,bool undo){
        lock(gate){
            if(!from.TryPeek(out var g)||Hash!=(undo?g.After:g.Before))throw new ChartEditException("HISTORY","history unavailable");
            var candidate=live.Fork();
            candidate.Traverse(g,undo,FailAt);
            var result=Review(candidate);
            if(result.hash!=(undo?g.Before:g.After))throw new ChartEditException("HISTORY","hash mismatch");
            VerifyResult(result.hash,candidate,result.view,past.Count+(undo?-1:1),future.Count+(undo?1:-1),result.raw.Length);
            to.Push(g);
            from.Pop();
            Install(candidate,result);
        }
    }
    // Only brand-new exclusive output streams held by the fixture runner. No path-based write API.
    internal void SaveCopy(FileStream output,RevisionKey expected){
        lock(gate){
            Check(expected);
            if(!output.CanWrite || !output.CanRead || !output.CanSeek || output.Position!=0 || output.Length!=0)
                throw new ChartEditException("OUTPUT","not a clean, matching lab destination");
            output.Write(bytes);output.Flush(true);output.Position=0;
            var data=new byte[bytes.Length];output.ReadExactly(data);
            if(!data.AsSpan().SequenceEqual(bytes)||output.ReadByte()!=-1)throw new IOException("readback");
        }
    }
}

// Compare against the separately loaded sealed M0.4 reader. No second serializer.
internal sealed partial class LegacyImage
{
    readonly byte[] data;
    readonly LegacyText.MgcfDocument? t;
    readonly LegacyBin.MgxcLayout? b;
    internal int Count {get;}
    static void Need(bool ok){if(!ok)throw new ChartEditException("UNPLANNED","unexpected structure or byte change");}
    internal LegacyImage(byte[] raw,bool text){
        data=raw;
        if(text){
            t=LegacyText.MgcfDocument.Parse(raw);
            Count=t.Rows.Count(x=>x.Note!=null);
            Need(t.Rebuild().AsSpan().SequenceEqual(raw));
        }else{
            b=LegacyBin.MgxcLayout.Inspect(raw);
            Need(b.Marker==4&&b.MatchesRebuild(raw));b.ValidateBindings();Count=b.Notes.Count;
        }
    }
    internal void Expect(LegacyImage dest,Op[] ops,int startColumns){
        var changed=ops.Where(o=>o.Target!=null).ToDictionary(o=>o.Target!.Index);
        var added=ops.Where(o=>o.Target==null).Select(o=>o.After!).ToArray();
        int delta=added.Length-ops.Count(o=>o.After==null);
        Need(dest.Count==Count+delta);
        if(b!=null){
            var z=dest.b!;
            Need(b.Masks.SequenceEqual(z.Masks)&&b.Chunks.Count==z.Chunks.Count&&data.Length+20*delta==dest.data.Length);
            for(int i=0;i<b.Chunks.Count;i++){
                var c=b.Chunks[i];var d=z.Chunks[i];Need(c.Tag==d.Tag);
                if(c.Tag=="dat2")Need(c.Length+20*delta==d.Length);
                else Need(data.AsSpan(c.Offset,8+c.Length).SequenceEqual(dest.data.AsSpan(d.Offset,8+d.Length)));
            }
            int j=0;
            for(int i=0;i<b.Notes.Count;i++){
                var old=b.Notes[i] with {Offset=0};
                if(changed.TryGetValue(i,out var op)){
                    if(op.After is not Shape n)continue;
                    old=old with{Tick=(uint)n.Tick,Byte7=(byte)n.X,Width=(byte)n.Width,Direction=n.Direction};
                }
                Need(old==z.Notes[j++] with{Offset=0});
            }
            foreach(var n in added)Need(z.Notes[j++] with{Offset=0}==
                new LegacyBin.RawNote(0,n.Type,0,n.Direction,0,0,0,(byte)n.Width,(byte)n.X,80,(uint)n.Tick,0,null));
            Need(j==z.Notes.Count);return;
        }
        static string N(long v)=>v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var rows=t!.Rows;var r=dest.t!.Rows;
        Need(t.HasBom==dest.t.HasBom&&rows.Count+delta==r.Count);
        int last=-1,ordinal=0,k=0,width=0;
        if(added.Length>0){
            // The sealed reader uses the input rows, independently of the candidate.
            // Insert directly after the last surviving note, even with blank lines.
            int index=0;
            bool zeroTemplate=false;
            for(int i=0;i<rows.Count;i++){
                var row=rows[i];
                if(row.Note is not { } note)continue;
                if(!changed.TryGetValue(index++,out var change) || change.After!=null)last=i;
                if(note.Kind is not ("e" or "f" or "d"))continue;
                if(width==0)width=row.Fields.Count;
                Need(row.Fields.Count==width && width is 10 or 11);
                if(width==11 && row.Fields[10]!="0"){
                    // A09 option=1 witnesses are never targets or append templates.
                    // Check the full literal row independently of the edit-side matcher.
                    Need(note.OptionValue==1&&!changed.ContainsKey(index-1));
                    Need(string.Join("\t",row.Fields) is
                        "e\tN\tU\tN\t14400\t2\t4\t8\t0\t0\t1" or
                        "f\tN\tN\tN\t14400\t2\t4\t8\t0\t0\t1" or
                        "d\tN\tN\tN\t14400\t2\t4\t8\t0\t0\t1");
                }else{
                    Need(width==10?note.OptionValue==null:note.OptionValue==0);
                    if(change==null||change.After!=null)zeroTemplate=true;
                }
            }
            if(startColumns is 10 or 11&&Op.TapSwap(ops)){
                Need(width==0||width==startColumns);
                width=startColumns;
                if(last<0){
                    Need(Count==1&&rows.Count>=2&&rows[^1].Note!=null);
                    last=rows.Count-2;
                    Need(rows[last].Fields.SequenceEqual(new[]{"BEGIN","NOTES"})&&rows[last].Ending=="\n");
                }
            }else if(Count==0){
                Need(AStudio.BlankSeed.TryRead(data,out var sourceLayout,out _)&&sourceLayout is "T" or "G");
                last=rows.Count-1;
                width=sourceLayout=="T"?11:10;
                Need(last>=0&&rows[last].Fields.SequenceEqual(new[]{"BEGIN","NOTES"})&&rows[last].Ending=="\n");
            }else if(width==0&&startColumns is 10 or 11){
                Need(last>=0&&rows.All(r=>r.Note is null or {Kind:"t" or "a",Depth:0,ParentLine:null}));
                width=startColumns;
            }else Need(last>=0 && width is 10 or 11 && zeroTemplate);
        }
        for(int i=0;i<rows.Count;i++){
            var line=rows[i];
            var fields=line.Fields.ToArray();
            bool drop=false;
            if(line.Note is {} orig&&changed.TryGetValue(ordinal++,out var op)){
                if(op.After is Shape n){
                    if(orig.Direction!=n.Dir)fields[2]=n.Dir;
                    if(orig.Tick!=n.Tick)fields[4]=N(n.Tick);
                    if(orig.X!=n.X)fields[5]=N(n.X);
                    if(orig.Width!=n.Width)fields[6]=N(n.Width);
                }else drop=true;
            }
            if(!drop){Need(line.Ending==r[k].Ending&&fields.SequenceEqual(r[k].Fields));k++;}
            if(i==last)foreach(var n in added){
                Need(width is 10 or 11 && r[k].Fields.SequenceEqual(new[]{n.Token,"N",n.Dir,"N",N(n.Tick),N(n.X),N(n.Width),"8","0","0","0"}.Take(n.IsNative?11:width))
                    && r[k].Ending==r[k-1].Ending);k++;
            }
        }
        Need(k==r.Count);
    }
}
