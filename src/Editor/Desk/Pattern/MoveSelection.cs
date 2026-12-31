namespace AStudio;

internal sealed partial class Controller
{
    // Use the same checks for substitutions as the existing move command. Its
    // geometry removes ALL selected sources before reserving final destinations.
    RepeatDraft Relocate(Frame f,RepeatSpec spec,ChartPoint target)
    {
        if(spec.Mode!=TimingMode.Copies||spec.Horizontal!=null||spec.Copies!=1||spec.Gap!=0||
            spec.Lanes!=0||spec.Percent!=100||spec.Divisions is <0 or >GridDensity.EveryTick)
            throw Fail("OPTIONS","移动参数无效，请重新预览");
        if(selection.Length>512)throw Fail("GROUP_SIZE","每次移动最多选择 512 枚短键");
        if(target.Tick is <0 or >1_000_000_000||target.Lane is <0 or >15)
            throw Fail("BOUNDS","移动目标超出时间或轨道范围");
        long start=selection.Min(i=>f.Items[i].Tick);
        int left=selection.Min(i=>f.Items[i].X);
        var rows=Prepare(f,f.Key,new Request(EditKind.Move,Ticks:target.Tick-start,Lanes:target.Lane-left));
        if(rows.Length!=selection.Length||rows.Any(c=>c.After is null||c.Before is null))
            throw Fail("STALE","选区已变化，请重新定位");
        f.Ledger.CheckGroup(f,rows,combinedMove:true);
        return new(f.Key,selection,spec,rows,target.Tick,rows.Max(c=>c.After!.Tick));
    }
}
