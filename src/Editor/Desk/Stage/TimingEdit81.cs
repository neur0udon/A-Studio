using M11;
namespace AStudio;

internal sealed partial class DesktopWindow {
    TempoText81 CurrentTiming81(){
        var data=road.Data??throw new InvalidOperationException("请先打开谱面。");
        if(data.NoteScroll813 is {} motion)return motion.Table;
        if(book.TimingLines81 is {} lines)return TempoText81.Parse(lines);
        var clock=data.Time;
        var rates=clock.Tempos.Select(t=>(Tick:checked((long)t.Tick),Bpm:(double)t.Value)).ToList();
        var beats=clock.Measures.Select(m=>(Bar:checked((int)m.Bar),m.Top,m.Bottom)).ToList();
        if(rates.Count==0||rates[0].Tick>0)rates.Insert(0,(0L,120d));
        if(beats.Count==0||beats[0].Bar>0)beats.Insert(0,(0,4,4));
        return new([..rates],[..beats]);
    }
    static Timing ChartClock81(TempoText81 table)=>new(
        [..table.Meters.Select(m=>new Meter(m.Bar,m.Top,m.Bottom))],
        [..table.ClockTempos813.Select(t=>new Tempo(t.Tick,t.Bpm))]);

    void ApplyTiming81(TempoText81 value){
        FlushCoord110();
        if(InspectingR5&&invalidCoord110)throw new InvalidOperationException("请先修正音符坐标。");
        var lines=value.Lines();
        var clock=ChartClock81(TempoText81.Parse(lines));
        _=new PreviewTiming(clock);
        _=new BeatGrid(clock);
        double tick=road.Tick;
        if(session.HasUnsaved||checkpoint.StorageFault)checkpoint.Flush();
        book.Publish81(session,"edit",[],[],null,null,lines);
        CloseCoord110();EndPath();ResetPile();ClearBrushHover();
        AttachPaths();SeekRoad(tick);RefreshRoad();
    }
}
