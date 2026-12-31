namespace AStudio;

// A spacing preview only changes the starting lanes of existing notes.
// Time, width, direction, order on the surface and physical row identity are preserved.
internal enum SpacingStyle { Left, Center, Right, Full, Span }

internal static class ChordSpacing
{
    internal static string Label(SpacingStyle style)=>style switch {
        SpacingStyle.Left=>"靠左",SpacingStyle.Center=>"居中",SpacingStyle.Right=>"靠右",
        SpacingStyle.Full=>"铺满",SpacingStyle.Span=>"两端固定",
        _=>throw new ChartEditException("OPTIONS","未知的同拍排布方式")
    };
    internal static bool Compact(SpacingStyle style)=>style is SpacingStyle.Left or SpacingStyle.Center or SpacingStyle.Right;

    // Starts and widths run left to right. Cumulative rounding spreads spare lanes
    // across all gaps, including when a slot cannot be divided exactly.
    internal static int[] Starts(int[] starts,int[] widths,SpacingStyle style,int gap)
    {
        if(!Enum.IsDefined(style)||gap is <0 or >14||starts.Length!=widths.Length||widths.Length is <2 or >16)
            throw new ChartEditException("OPTIONS","请选择同一拍上的两枚或更多短键。");
        int total=0;
        for(int i=0;i<widths.Length;i++){
            if(widths[i] is <1 or >16||starts[i]<0||starts[i]>16-widths[i]||i>0&&starts[i-1]+widths[i-1]>starts[i])
                throw new ChartEditException("BOUNDS","原选区存在重叠或越界，无法保留左右次序。");
            total+=widths[i];
        }
        int spaces=widths.Length-1;
        int left=0,extra=16-total;
        if(Compact(style)){
            extra=gap*spaces;
            int free=16-total-extra;
            if(free<0)throw new ChartEditException("BOUNDS",$"共需 {total+extra} 轨。本拍间隙最多 {(16-total)/spaces} 轨。");
            left=style switch{SpacingStyle.Center=>free/2,SpacingStyle.Right=>free,_=>0};
        }else if(style==SpacingStyle.Span){
            left=starts[0];extra=starts[^1]+widths[^1]-left-total;
        }
        int[] x=new int[widths.Length];
        for(int i=0,cursor=left;i<x.Length;cursor+=widths[i++])
            x[i]=cursor+(2*i*extra+spaces)/(2*spaces);
        return x;
    }
}
internal sealed partial class Controller
{
    RepeatDraft SpaceChords(Frame f,RepeatSpec spec,SpacingStyle style)
    {
        if(spec.Mode!=TimingMode.Copies||spec.Copies!=1||spec.Lanes!=0||spec.Percent!=100||
            spec.Divisions is <0 or >GridDensity.EveryTick||spec.Gap is <0 or >14||!Enum.IsDefined(style))
            throw Fail("OPTIONS","同拍排布参数无效");
        if(selection.Length>512)throw Fail("GROUP_SIZE","每次排布最多选择 512 枚短键");
        var chosen=selection.Select(i=>f.Items[i]).ToArray();
        foreach(var item in chosen)
            if(item.Reference==null)throw Fail("PROTECTED",$"{item.Location} 为只读记录，请先仅选可编辑项。");
        var changes=new List<Change>();
        int groups=0;
        foreach(var group in chosen.GroupBy(n=>(n.Tick,Air:n.Reference!.Short.Kind==Variant.AirUC))
                                    .OrderBy(g=>g.Key.Tick).ThenBy(g=>g.Key.Air)){
            var items=group.OrderBy(n=>n.X).ThenBy(n=>n.Index).ToArray();
            if(items.Length<2)continue;
            groups++;
            int[] starts;
            try{starts=ChordSpacing.Starts(items.Select(n=>n.X).ToArray(),items.Select(n=>n.Width).ToArray(),style,spec.Gap);}
            catch(ChartEditException e){throw Fail(e.Code,$"tick {group.Key.Tick} · {e.Message}");}
            for(int i=0;i<items.Length;i++){
                var note=items[i].Reference!.Short;
                if(note.X!=starts[i])changes.Add(new(items[i].Index,note,note with{X=starts[i]}));
            }
        }
        if(groups==0)throw Fail("EMPTY","地面和 AIR 分层排布。每层至少两枚同拍短键，单键保持原位。");
        if(changes.Count==0)throw Fail("NO_CHANGE","当前选区已是这种排布，可换一种方式或调整间隙。");
        var rows=changes.OrderBy(n=>n.Index).ToImmutableArray();
        Validate(f,rows);
        f.Ledger.CheckGroup(f,rows);
        return new(f.Key,selection,spec,rows,rows.Min(c=>c.After!.Tick),rows.Max(c=>c.After!.Tick));
    }
}
