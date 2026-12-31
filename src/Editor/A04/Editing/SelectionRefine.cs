namespace AStudio;

internal sealed partial class Controller {
    // Selection changes only use identities from the displayed revision.
    // Retain the previous order so that implicit paste keeps its first anchor.
    internal void ToggleAt(RevisionKey key,int index)=>doc.Exclusive(()=>{
        var f=doc.View;Sync(f);
        if(f.Key!=key)throw Stale();
        CheckContext(false);
        if((uint)index>=(uint)f.Items.Length||f.Items[index].Index!=index)
            throw Fail("TARGET","未找到所选物件");
        var remaining=selection.Contains(index)?selection.Remove(index):selection.Add(index);
        selection=remaining;preview=[];draft=null;
    });
    internal void SubtractBox(RevisionKey key,long from,long to,int left,int right)=>doc.Exclusive(()=>{
        var f=doc.View;Sync(f);
        if(f.Key!=key)throw Stale();
        CheckContext(false);
        if(from<0||from>=to||to>1_000_000_001||left<0||left>=right||right>16)
            throw Fail("BOUNDS","选框必须为有效的半开区间");
        // Only selected records can be removed. Tracks and time are half open,
        // including partial intersections with a wide note.
        var next=selection.Where(i=>{
            var n=f.Items[i];
            return n.Tick<from||n.Tick>=to||n.X>=right||n.X+n.Width<=left;
        }).ToImmutableArray();
        if(next.Length==selection.Length)return;
        selection=next;preview=[];draft=null;
    });
    internal void KeepType(RevisionKey key,int type)=>doc.Exclusive(()=>{
        var f=doc.View;Sync(f);
        if(f.Key!=key)throw Stale();
        CheckContext(false);
        if(type is not (1 or 2 or 3 or 4 or 7))throw Fail("TYPE","未识别的短键类别");
        if(selection.IsEmpty)throw Fail("EMPTY","请先选取需要筛选的物件");
        var next=selection.Where(i=>f.Items[i].Reference?.Short.Type==type).ToImmutableArray();
        if(next.IsEmpty)throw Fail("EMPTY","选区内没有该类可编辑短键，已保留选区");
        if(next.Length==selection.Length)throw Fail("NO_CHANGE","选区中已全部为该类短键");
        selection=next;preview=[];draft=null;
    });
}
