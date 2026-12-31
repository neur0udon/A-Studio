namespace AStudio;

internal sealed partial class Controller {
    internal RepeatDraft FindVacancy(RevisionKey key,Placement desired,int divisions)=>Read(()=>{
        var f=doc.View;
        draft=null;
        if(key!=f.Key)throw Stale();
        var clip=desired.Snapshot;var at=desired.Anchor;
        if(at.Lane is <0 or >15)throw Fail("BOUNDS","请选择 X 00 至 X 15");
        if(clip.Notes.IsDefaultOrEmpty||clip.Notes.Length>512)throw Fail("GROUP_SIZE","片段不可用");
        int span=clip.Notes.Max(n=>n.X+n.Width)-clip.Left;
        if(span is <1 or >16)throw Fail("BOUNDS","片段宽度超出限制");
        var spec=new RepeatSpec(1,0,0,divisions,TimingMode.Transfer);
        // An earlier time, a direction conversion and a partial paste would
        // change what the user asked to place. Only retry a physical overlap.
        foreach(int lane in Enumerable.Range(0,17-span).OrderBy(x=>Math.Abs(x-at.Lane)).ThenBy(x=>x)){
            var candidate=desired with{Anchor=new(at.Tick,lane)};
            try{return draft=ArrangePlacement(f,spec,candidate);}
            catch(ChartEditException e)when(e.Code=="LANE_OVERLAP"){}
        }
        throw Fail("NO_SPACE","同一时间没有能放下整段的起轨，请换一个时间");
    });
}

internal sealed partial class DeskSession {
    internal static bool CanRelocate(Phrase? clip,ChartPoint at,string error){
        if(clip==null||clip.Notes.IsDefaultOrEmpty||at.Tick is <0 or >DeskMotion.Limit)return false;
        if(clip.Notes.Any(n=>n.Tick-clip.First>DeskMotion.Limit-at.Tick))return false;
        return error=="LANE_OVERLAP"||error=="BOUNDS"&&
            clip.Notes.Any(n=>n.X-clip.Left+n.Width+at.Lane>16);
    }
    internal RepeatDraft NearestClip(RevisionKey key,ChartPoint point,bool basic){
        RequireReady();
        return Router.Control.FindVacancy(key,new(Clip??throw new InvalidOperationException("请先暂存片段"),point,basic),Divisions);
    }
}
