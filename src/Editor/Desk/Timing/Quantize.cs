namespace AStudio;

internal sealed partial class Controller {
    // Each movement is rounded once, with ties going towards the target.
    static long Pull(long delta,int percent)=>Math.Sign(delta)*((Math.Abs(delta)*percent+50)/100);
    RepeatDraft Quantize(Frame f,RepeatSpec spec){
        if(spec.Mode is not (TimingMode.ByTick or TimingMode.WholeGroup) ||
           spec.Percent is not (25 or 50 or 75 or 100)||spec.Copies!=1||spec.Lanes!=0||spec.Gap!=0)
            throw Fail("OPTIONS","对齐参数无效");
        if(spec.Divisions is <1 or >GridDensity.EveryTick)throw Fail("GRID","请先选择每拍分度，自由模式没有目标格线");
        if(selection.Length>512)throw Fail("GROUP_SIZE","每次对齐最多选择 512 枚短键");
        var ordered=selection.Order().Select(i=>f.Items[i]).ToArray();
        var deltas=new Dictionary<long,long>();
        long Delta(long t){
            if(!deltas.TryGetValue(t,out long dt))deltas.Add(t,dt=Pull(doc.Snap(t,spec.Divisions)-t,spec.Percent));
            return dt;
        }
        foreach(var item in ordered){
            if(item.Reference==null)throw Fail("PROTECTED",$"{item.Location} 为只读记录");
            if(item.Reference.Short.Kind==Variant.Flick)throw Fail("N_EXISTING","存量 FLICK N 不能移动时间");
        }
        bool whole=spec.Mode==TimingMode.WholeGroup;
        long anchor=ordered.Min(t=>t.Tick);
        long common=whole?Delta(anchor):0;
        var changes=ImmutableArray.CreateBuilder<Change>();
        foreach(var item in ordered){
            var n=item.Reference!.Short;
            long offset=whole?common:Delta(n.Tick);
            if(offset==0)continue;
            var next=Shift(n,offset,0);
            if(next.Tick is <0 or >1_000_000_000)throw Fail("BOUNDS","整组移动会使部分物件超出可写时间范围");
            changes.Add(new(item.Index,n,next));
        }
        if(changes.Count==0)throw Fail("NO_CHANGE",whole?"最早一拍已对齐或偏移不足 1 tick":"所选位置已对齐或偏移不足 1 tick");
        var rows=changes.ToImmutable();
        // Validate the entire final geometry. Stationary members of this selection still occupy lanes.
        Validate(f,rows);
        f.Ledger.CheckGroup(f,rows);
        return new(f.Key,selection,spec,rows,rows.Min(c=>c.After!.Tick),rows.Max(c=>c.After!.Tick));
    }
}
