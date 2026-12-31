namespace AStudio;

// This link is scoped to one controller and exactly one post-placement revision.
// The undo log stores only ordinary adds and ordinary direction edits. No file
// path, slot number or direction permission is persisted in a new file format.
internal sealed partial class Controller
{
    sealed record PlacedBasics(RepeatDraft Draft,int Begin,int Count);
    PlacedBasics? placed;

    static PlacedBasics? RetainDirections(Frame frame,RepeatDraft applied){
        if(applied.Placement is not {Basic:true} p)return null;
        int count=0;
        for(int i=0;i<applied.Rows.Length;i++)
            if(applied.Rows[i].After!.Kind!=p.Snapshot.Notes[i].Kind)count++;
        return count==0?null:new(applied,frame.Items.Length,count);
    }
    internal int DirectionCount(Phrase? clip)=>Read(()=>
        placed is {} p&&ReferenceEquals(p.Draft.Placement!.Snapshot,clip)?p.Count:0);
    internal void ForgetDirections()=>doc.Exclusive(()=>{
        placed=null;
        if(draft?.Spec.RestoreDirections==true)draft=null;
    });

    internal RepeatDraft PlanDirections(RevisionKey key,Phrase clip,int divisions)=>Read(()=>{
        draft=null;
        var f=doc.View;
        if(f.Key!=key||placed is not {} p||!ReferenceEquals(p.Draft.Placement!.Snapshot,clip))throw Stale();
        return draft=ArrangeDirections(f,new RepeatSpec(1,0,0,divisions,TimingMode.Transfer){RestoreDirections=true});
    });

    RepeatDraft ArrangeDirections(Frame f,RepeatSpec spec){
        CheckContext(true);
        if(!preview.IsEmpty)throw Fail("PREVIEW","请先完成拖动");
        if(placed is not {} p||p.Draft.Placement is not {Basic:true} original||
            spec!=new RepeatSpec(1,0,0,spec.Divisions,TimingMode.Transfer){RestoreDirections=true}||
            spec.Divisions is <0 or >GridDensity.EveryTick)throw Stale();
        var first=p.Draft;
        var shapes=original.Snapshot.Notes;
        var point=original.Anchor;
        if(first.Key.Document!=f.Key.Document||first.Key.Revision+1!=f.Key.Revision||
            shapes.IsDefaultOrEmpty||shapes.Length>512||shapes.Length!=first.Rows.Length||
            p.Begin<0||f.Items.Length!=p.Begin+shapes.Length)throw Stale();
        var rows=ImmutableArray.CreateBuilder<Change>(p.Count);
        for(int j=0;j<shapes.Length;j++){
            int i=p.Begin+j;
            var item=f.Items[i];
            // Appends occupy the suffix in physical order, even for text with
            // trailing empty lines and placements whose times are not sorted.
            if(item.Index!=i||item.Reference is not {} reference||first.Rows[j] is not {Index:-1,Before:null,After:{} basic}||
                reference.Short!=basic)throw Stale();
            var source=shapes[j];
            var next=Shift(source,point.Tick-original.Snapshot.First,point.Lane-original.Snapshot.Left);
            if(basic.IsNative&&basic==next)continue;
            if(next.Kind==Variant.Flick||next.Type!=basic.Type||basic with{Kind=next.Kind}!=next||
               basic.Kind is not (Variant.ExUp or Variant.FlickAuto or Variant.Damage))
                throw Fail("DIRECTION","目标不再是本次放置的基础短键，请重新预览");
            if(next!=basic)rows.Add(new(i,basic,next));
        }
        if(rows.Count==0||rows.Count!=p.Count)throw Stale();
        var changes=rows.MoveToImmutable();
        Validate(f,changes);
        f.Ledger.CheckDirections(f,changes);
        return new(f.Key,selection,spec,changes,changes.Min(r=>r.After!.Tick),changes.Max(r=>r.After!.Tick));
    }
}

internal readonly partial record struct LedgerSize
{
    internal LedgerSize CheckDirections(Frame f,ImmutableArray<Change> changes){
        int size=Current.Bytes;
        foreach(var row in changes){
            if(row.Index<0||row.Before is not {} before||row.After is not {} after||
                before.Type!=after.Type||before.Kind==after.Kind||before with{Kind=after.Kind}!=after||
                before.Kind is not (Variant.ExUp or Variant.FlickAuto)||after.Kind==Variant.Flick)
                throw new InvalidDataException("预览仅允许基础方向改向");
            // All supported direction tokens are ASCII. In T/G an RL, RR or IO
            // occupies one byte more than its basis. Binary records stay 20 bytes.
            if(f.Layout!="B")size=checked(size+after.Dir.Length-before.Dir.Length);
        }
        return ReservePreview(f,changes,size,0);
    }
}

internal sealed partial class DeskSession
{
    internal int DirectionCount=>Router.Control.DirectionCount(Clip);
    internal RepeatDraft PreviewDirections(RevisionKey key){
        if(Router.Captured)throw new InvalidOperationException("请先完成拖动");
        if(Clip is not {} snapshot||DirectionCount==0)
            throw new ChartEditException("STALE","请先按「基础 A/U」放置有方向的片段");
        return Router.Control.PlanDirections(key,snapshot,Divisions);
    }
}
