namespace AStudio;

// A snapshot only holds value types / immutable shapes. It never owns a live
// source controller, physical row, clipboard service or file path.
internal sealed record Phrase(string Track,int Revision,ImmutableArray<Shape> Notes,long First,int Left){
    internal ChartPoint Home=>new(First,Left);
}
internal sealed record Placement(Phrase Snapshot,ChartPoint Anchor,bool Basic);

internal sealed partial class Controller {
    internal Phrase Freeze(RevisionKey expected,string track)=>Read(()=>{
        var f=doc.View;
        if(expected!=f.Key)throw Stale();
        CheckContext(true);
        if(!preview.IsEmpty)throw Fail("PREVIEW","请先结束拖动");
        if(selection.IsEmpty||selection.Length>512)throw Fail("GROUP_SIZE","请选择 1 至 512 枚短键");
        var notes=selection.Order().Select(i=>{
            var item=f.Items[i];
            if(item.Reference is not {} t)throw Fail("PROTECTED",$"{item.Location} 为只读行，片段未替换");
            if(t.Short.Kind==Variant.Flick)throw Fail("N_CREATE","存量 FLICK N 不可暂存为新片段");
            return t.Short;
        }).ToImmutableArray();
        draft=null;placed=null;
        return new Phrase(track,f.Key.Revision,notes,notes.Min(n=>n.Tick),notes.Min(n=>n.X));
    });
    internal RepeatDraft PlanPlacement(RevisionKey key,Placement target,int divisions)=>Read(()=>{
        draft=null;
        var f=doc.View;
        if(f.Key!=key)throw Stale();
        return draft=ArrangePlacement(f,new(1,0,0,divisions,TimingMode.Transfer),target);
    });
    RepeatDraft ArrangePlacement(Frame f,RepeatSpec spec,Placement target){
        CheckContext(true);
        if(!preview.IsEmpty)throw Fail("PREVIEW","请先结束拖动");
        var clip=target.Snapshot;var p=target.Anchor;
        if(clip.Notes.IsDefaultOrEmpty||clip.Notes.Length>512)throw Fail("GROUP_SIZE","片段内容不可用");
        if(p.Tick is <0 or >1_000_000_000 || p.Lane is <0 or >15)throw Fail("BOUNDS","片段锚点越界");
        if(!f.NativeLayers&&clip.Notes.Any(n=>n.IsNative))throw LaneClaims.LayerDenied();
        if(AppendError(f) is {} code)throw Fail(code,"当前谱面没有可追加的模板");
        // A matching direction is proven by an existing editable key in the
        // destination, never by the source or by another member of this batch.
        var available=f.Items.Where(i=>i.Reference!=null)
            .Select(i=>(i.Reference!.Short.Kind,i.Width)).ToHashSet();
        var edits=ImmutableArray.CreateBuilder<Change>(clip.Notes.Length);
        foreach(var sourceNote in clip.Notes){
            if(sourceNote.Kind==Variant.Flick)throw Fail("N_CREATE","禁止复制存量 FLICK N");
            var note=Shift(sourceNote,p.Tick-clip.First,p.Lane-clip.Left);
            if(note.Tick is <0 or >1_000_000_000 || note.X<0||note.Width is <1 or >16||note.X>16-note.Width)
                throw Fail("BOUNDS","片段越界，整组未放置");
            if(target.Basic){
                if(note.Type==2)note=note with{Kind=Variant.ExUp};
                if(note.Type==3)note=note with{Kind=Variant.FlickAuto};
            }else if(!note.IsNative&&note.Kind is not (Variant.FlickAuto or Variant.ExUp or Variant.Damage)&&
                      !available.Contains((note.Kind,note.Width))){
                throw Fail("DIRECTION_SOURCE",$"目标缺少同方向、宽 {note.Width} 的 {note.Token} {note.Dir}。可选「基础 A/U」后再改向");
            }
            edits.Add(new(-1,null,note));
        }
        var rows=edits.MoveToImmutable();
        Validate(f,rows);
        f.Ledger.CheckGroup(f,rows);
        return new(f.Key,selection,spec,rows,rows.Min(c=>c.After!.Tick),rows.Max(c=>c.After!.Tick),target);
    }
}

internal sealed partial class DeskSession {
    internal Phrase? Clip {get;private set;}
    (RevisionKey Key,ChartPoint Point,bool Entered)? pin;
    internal ChartPoint? TypedPaste=>pin is {Entered:true} p&&CursorPinned?p.Point:null;
    internal ChartPoint? Pin=>pin is {} s&&s.Key==Doc.View.Key?s.Point:null;
    internal event Action<ChartPoint>? Pinned;
    internal void PinPlacement(ChartPoint point){
        rightOrigin=point.Tick;
        SetPin(point,false);
    }
    void SetPin(ChartPoint point,bool entered){
        if(Router.Captured||!Router.Control.Preview.IsEmpty)throw new InvalidOperationException("请先结束拖动");
        if(Router.Control.Pattern?.Placement!=null)Router.Control.DiscardPattern();
        pin=(Doc.View.Key,point,entered);LocatedAt(point.Tick);
        Pinned?.Invoke(point);
    }
    internal Phrase FreezeSelection(RevisionKey key){
        if(Router.Captured)throw new InvalidOperationException("请先结束拖动");
        return Clip=Router.Control.Freeze(key,Track);
    }
    internal void ForgetClip(){
        Router.Control.DiscardPattern();
        Router.Control.ForgetDirections();
        Clip=null;
    }
    internal RepeatDraft PreviewClip(RevisionKey key,ChartPoint point,bool basic){
        if(Router.Captured)throw new InvalidOperationException("请先结束拖动");
        return Router.Control.PlanPlacement(key,new(Clip??throw new InvalidOperationException("请先暂存片段"),point,basic),Divisions);
    }
    internal void ApplyClip(RepeatDraft preview){
        if(Router.Captured||preview.Placement is not {} placement||!ReferenceEquals(placement.Snapshot,Clip))
            throw new ChartEditException("STALE","片段或目标已改变，请重新预览");
        Router.Control.ConfirmPattern(preview);
    }
}
