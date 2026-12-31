namespace AStudio;

internal enum TimingMode { Copies, ByTick, WholeGroup, Transfer }
internal readonly record struct RepeatSpec(int Copies,int Gap,int Lanes,int Divisions,
    TimingMode Mode=TimingMode.Copies,int Percent=100){ internal SpacingStyle? Horizontal {get;init;} internal ChartPoint? Destination {get;init;} internal bool RestoreDirections {get;init;} }
internal sealed record RepeatDraft(RevisionKey Key,ImmutableArray<int> Selection,RepeatSpec Spec,
    ImmutableArray<Change> Rows,long First,long Last,Placement? Placement=null);
internal readonly record struct MeterSegment(long Bar,decimal Tick,int Top,int Bottom);
internal static class RepeatGrid {
    internal static MeterSegment[] Timings(Document doc)=>
        doc.Signatures.Select(m=>new MeterSegment(m.Bar,(decimal)m.Tick,m.Top,m.Bottom)).ToArray();
    static ChartEditException Bad()=>new("GRID","重复位置超出允许的节拍范围");
    internal static long[] Offsets(MeterSegment[] marks,long anchor,RepeatSpec s){
        if(anchor<0||anchor>1_000_000_000||s.Copies is <1 or >64||s.Gap is <0 or >GridDensity.EveryTick||
           s.Lanes is <-15 or >15||s.Divisions is <0 or >GridDensity.EveryTick)throw Bad();
        if(s.Gap==0&&s.Lanes==0)throw new ChartEditException("NO_CHANGE","同拍重复请设置每份左移或右移的轨数");
        var offsets=new long[s.Copies];
        if(s.Gap==0)return offsets;
        if(s.Divisions==0){
            for(int j=0;j<s.Copies;j++){
                offsets[j]=(j+1L)*s.Gap;
                if(anchor+offsets[j]>1_000_000_000)throw Bad();
            }
            return offsets;
        }
        if(marks.Length==0||marks[0].Bar!=0||marks[0].Tick!=0)throw Bad();
        var starts=new MeterOrigin[marks.Length];
        starts[0]=MeterOrigin.Zero;
        int at=0;
        for(int i=0;i<marks.Length;i++){
            var m=marks[i];
            if(m.Bottom is <1 or >64||m.Top is <1 or >4096||m.Bar is <0 or >1_000_000_001||
                m.Tick<0||m.Tick>1_000_000_001||i>0&&(m.Tick<=marks[i-1].Tick||m.Bar<=marks[i-1].Bar))throw Bad();
            if(i>0){
                var prior=marks[i-1];
                starts[i]=starts[i-1].AddBars(m.Bar-prior.Bar,prior.Top,prior.Bottom);
            }
            if(starts[i].Tick<=anchor)at=i;
        }
        long denom(int i)=>(long)marks[i].Bottom*s.Divisions;
        // A full beat keeps its musical duration in each meter. For
        // sub-tick subdivisions advance one integer tick per grid cell.
        bool useTick(int i)=>s.Gap!=s.Divisions&&denom(i)>1920;
        long cell=useTick(at)?anchor-starts[at].Mark():starts[at].Nearest(anchor,denom(at));
        // Advance in ordinal grid cells. The exact boundary belongs to the new meter.
        // Round only the final absolute grid mark, retaining the source's off-grid phase.
        long Position(){
            while(at+1<marks.Length){
                long span=useTick(at)?starts[at+1].Mark()-starts[at].Mark():
                    checked((marks[at+1].Bar-marks[at].Bar)*marks[at].Top*s.Divisions);
                if(cell<span)break;
                cell-=span;at++;
            }
            if(useTick(at))return starts[at].Mark()+cell;
            return starts[at].Mark(cell,denom(at));
        }
        long basis=Position(),previous=0;
        for(int n=0;n<s.Copies;n++){
            cell+=s.Gap;
            long dt=Position()-basis;
            if(dt<=previous||dt>1_000_000_000-anchor)throw Bad();
            previous=offsets[n]=dt;
        }
        return offsets;
    }
}

internal sealed partial class Controller {
    RepeatDraft? draft;
    internal RepeatDraft? Pattern=>Read(()=>draft);
    internal void DiscardPattern()=>doc.Exclusive(()=>draft=null);
    RepeatDraft Arrange(Frame f,RepeatSpec spec){
        CheckContext(true);
        if(!preview.IsEmpty)throw Fail("PREVIEW","请先结束拖动或微调");
        if(spec.RestoreDirections)throw Stale();
        if(selection.IsEmpty)throw Fail("EMPTY","请先选择要重复的短键");
        if(spec.Destination is {} destination)return Relocate(f,spec,destination);
        if(spec.Horizontal is {} style)return SpaceChords(f,spec,style);
        if(spec.Mode!=TimingMode.Copies)return Quantize(f,spec);
        if(spec.Copies is <1 or >64||selection.Length>512/spec.Copies)
            throw Fail("GROUP_SIZE","一次最多生成 512 枚短键，副本数为 1 到 64");
        var seeds=selection.Order().Select(index=>{
            var item=f.Items[index];
            if(item.Reference is not {} reference)throw Fail("PROTECTED",$"{item.Location} 为只读记录");
            var note=reference.Short;
            if(note.Kind==Variant.Flick)throw Fail("N_CREATE","存量 FLICK N 不能重复复制");
            return note;
        }).ToArray();
        if(AppendError(f) is {} code)throw Fail(code,"模板缺少可用于追加的独立短键");
        long first=seeds.Min(n=>n.Tick),last=seeds.Max(n=>n.Tick);
        var shifts=RepeatGrid.Offsets(RepeatGrid.Timings(doc),first,spec);
        var rows=ImmutableArray.CreateBuilder<Change>(seeds.Length*spec.Copies);
        for(int j=0;j<spec.Copies;j++)foreach(var seed in seeds){
            var n=Shift(seed,shifts[j],(j+1)*spec.Lanes);
            if(n.X<0||n.X+n.Width>16||n.Tick>1_000_000_000)
                throw Fail("BOUNDS",$"第 {j+1} 份超出 16 轨或时间范围，未放置任何副本");
            rows.Add(new(-1,null,n));
        }
        var pending=rows.MoveToImmutable();
        Validate(f,pending);
        f.Ledger.CheckGroup(f,pending);
        return new(f.Key,selection,spec,pending,first+shifts[0],last+shifts[^1]);
    }
    internal RepeatDraft PlanPattern(RevisionKey key,RepeatSpec spec){
        RepeatDraft? result=null;
        doc.Exclusive(()=>{
            var f=doc.View;Sync(f);draft=null;
            if(key!=f.Key)throw Stale();
            result=draft=Arrange(f,spec);
        });
        return result!;
    }
    internal void ConfirmPattern(RepeatDraft ticket)=>doc.Exclusive(()=>{
        var f=doc.View;Sync(f);var active=draft;draft=null;
        if(active==null||!ReferenceEquals(ticket,active)||active.Key!=f.Key||active.Selection!=selection)throw Stale();
        var test=active.Spec.RestoreDirections?ArrangeDirections(f,active.Spec):
            active.Placement is {} target?ArrangePlacement(f,active.Spec,target):Arrange(f,active.Spec);
        if(!test.Rows.SequenceEqual(active.Rows))throw Stale();
        var next=RetainDirections(f,test);
        Publish(f,test.Rows);
        // Install only after the base edit was committed. A failed second
        // edit keeps the link valid for a new preview on the unchanged frame.
        placed=next;
    });
}

internal readonly partial record struct LedgerSize {
    // Exact for the fixed LF text templates and the fixed 20-byte MGXC short-note rows.
    // Reserve the immediate undo and redo as well, without writing any of the three records.
    internal LedgerSize CheckGroup(Frame f,ImmutableArray<Change> changes,bool combinedMove=false){
        int size=Current.Bytes;
        int added=0;
        foreach(var c in changes){
            var n=c.After!;
            if(c.Before is {} prior){
                if(prior with{Tick=n.Tick,X=n.X}!=n||(!combinedMove&&prior.Tick!=n.Tick&&prior.X!=n.X))
                    throw new InvalidDataException("unexpected change in position-only preview");
                if(f.Layout!="B")size=checked(size+Digits(n.Tick)-Digits(prior.Tick)+Digits(n.X)-Digits(prior.X));
                continue;
            }
            if(!n.IsNative)added++;
            size=checked(size+(f.Layout=="B"?20:FormattableString.Invariant(
                $"{n.Token}\tN\t{n.Dir}\tN\t{n.Tick}\t{n.X}\t{n.Width}\t8\t0\t0\n").Length+(n.IsNative||f.Layout=="T"?2:0)));
        }
        static int Digits(long tick)=>tick.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        return ReservePreview(f,changes,size,added);
    }
    LedgerSize ReservePreview(Frame f,ImmutableArray<Change> changes,int size,int added){
        var next=f with{Key=f.Key with{Revision=checked(f.Key.Revision+1)},ShortRows=f.ShortRows+added,
                        UndoCount=f.UndoCount+1,RedoCount=0};
        Entry Step(Frame v,string mode,Change[] rows)=>new(v.Key.Revision,f.Key.Hash,f.Key.Hash,mode,rows);
        var applied=Append(next,Step(next,"edit",changes.ToArray()),size,false);
        var back=f with{Key=f.Key with{Revision=checked(f.Key.Revision+2)},RedoCount=1};
        var undo=applied.Append(back,Step(back,"undo",[]),Current.Bytes,false);
        var replay=next with{Key=f.Key with{Revision=checked(f.Key.Revision+3)}};
        _=undo.Append(replay,Step(replay,"redo",[]),size,false);
        return applied;
    }
}
