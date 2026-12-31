namespace AStudio;

// Compute a four-neighbour-distance view. Ignore duplicate ticks (simultaneous
// presses) and cap the radius for empty or very sparse sections.
internal readonly record struct DetailView(double Origin,double Range) {
    internal static DetailView At(long focus,long gap){
        if(focus<0||focus>DeskMotion.Limit||gap<=0)
            throw new ChartEditException("BOUNDS","细看位置越界");
        double range=Math.Min(120L,gap)*4;
        return new(Math.Clamp(focus-range/2,0,DeskMotion.Limit-range),range);
    }
}
internal sealed partial class Locator {
    internal long Nearby(RevisionKey key,long focus){
        Check(key);
        var times=Times(LocateKind.Any);
        int pos=Array.BinarySearch(times,focus);
        int left=pos>=0?pos-1:(~pos)-1;
        int right=pos>=0?pos+1:~pos;
        long gap=120;
        if(left>=0)gap=Math.Min(gap,focus-times[left]);
        if(right<times.Length)gap=Math.Min(gap,times[right]-focus);
        return gap;
    }
}
internal sealed partial class DeskSession {
    readonly Dictionary<string,(Guid Document,DetailView Original,DetailView Zoom)> details=new();
    internal bool InDetail=>details.TryGetValue(Track,out var saved)&&saved.Document==Doc.View.Key.Document&&
        saved.Zoom==new DetailView(Origin,Range);

    // Switching tracks remembers each viewport. A pan, manual zoom or jump
    // that changes it retires the old return point for that track only.
    internal void RefreshDetail(){
        if(!InDetail&&Viewing==null)details.Remove(Track);
    }
    internal void ToggleDetail(RevisionKey key,long? target,RepeatDraft? draft){
        RequireReady();
        if(key!=Doc.View.Key||!ReferenceEquals(Router.Control.Pattern,draft)||draft!=null&&key!=draft.Key)
            throw new ChartEditException("STALE","谱面或预览已经改变，请重新定位");
        if(InDetail&&Viewing==null){
            var saved=details[Track].Original;
            details.Remove(Track);
            (Origin,Range)=(saved.Origin,saved.Range);
            Notify("已还原细看前的视野");
            return;
        }
        if(target is not long focus)throw new ChartEditException("ORIGIN","请先定位一个 tick 或打开预览");
        if(focus is <0 or >DeskMotion.Limit)throw new ChartEditException("BOUNDS","细看位置越界");
        long gap=Index().Nearby(key,focus);
        if(draft!=null){
            foreach(var change in draft.Rows){
                if(change.After is {} row&&row.Tick!=focus)
                    gap=Math.Min(gap,Math.Abs(row.Tick-focus));
            }
        }
        var zoom=DetailView.At(focus,gap);
        details[Track]=(key.Document,new(Origin,Range),zoom);
        (Origin,Range)=(zoom.Origin,zoom.Range);
        Notify($"细看 tick {focus}　·　可见 {zoom.Range:0} tick　·　点「还原」返回原视野");
    }
}
internal sealed partial class DesktopWindow {
    void Detail(RevisionKey key){
        if(patternBar?.IsVisible==true&&!MatchingPattern())
            throw new ChartEditException("STALE","预览已经改变，请重新预览");
        bool history=session.Viewing!=null;
        long? tick=shownPattern is {} p?(ReferenceEquals(viewingEnd,p)?p.Last:p.First):session.NavigationTick;
        session.ToggleDetail(key,tick,shownPattern);
        if(history&&tick is long seen)session.UseGuideTick(seen);
        canvas.Focus();
    }
}
