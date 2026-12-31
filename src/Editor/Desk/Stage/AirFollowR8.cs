namespace AStudio;

internal sealed partial class Controller {
    // Use the controller's own width/left-edge rules, including ExactSite110.
    internal Shape? MoveTargetR8(RevisionKey key,Request request,int row)=>Read<Shape?>(()=>
        Prepare(doc.View,key,request) is [{Index:var index,After:{} point}]&&index==row?point:null);
}

internal sealed partial class DesktopWindow {
    sealed record AirFollowerR8(int Row,InkPath? Moved);
    bool SingleFollowR8=>road.Air&&!road.BatchR7&&road.RangeTickR7==null&&
        road.ActionsR7.Count==0&&road.Parts.Count<=1&&road.Marked.Count<=1;

    static bool SameSiteR8(PenNode a,PenNode b)=>
        a.Tick==b.Tick&&a.Width==b.Width&&a.LaneX==b.LaneX;

    // Both ends must be clear. An overlapping cap, a second arrow, a
    // protected row or the start of another line makes ownership ambiguous.
    AirFollowerR8? FindArrowR8(PenNode from,PenNode to,int groundRow=-1,Guid? groundPath=null){
        if(!SingleFollowR8||SameSiteR8(from,to)||road.Data is not {} data||
           data.Frame.Key!=session.Doc.View.Key||to.Width is <1 or >16||Math.Abs(to.AxisX)>1024)return null;
        bool Touches(long tick,double left,double width){
            bool Overlaps(PenNode site)=>site.Tick==tick&&left<Math.Round(site.LaneX+site.Width,6)&&
                site.LaneX<Math.Round(left+width,6);
            return Overlaps(from)||Overlaps(to);
        }
        if(data.AirStarts109.Contains((from.Tick,from.LaneX,from.Width))||
           data.AirStarts109.Contains((to.Tick,to.LaneX,to.Width)))return null;
        AirFollowerR8? found=null;
        if(data.Chart is {} chart){
            bool Clear(long tick){
                for(int k=chart.First(tick);k<data.ByTime.Length;k++){
                    int index=data.ByTime[k];
                    var n=chart.Physical[index];
                    if(n.Tick!=tick)break;
                    if(index==groundRow)continue;
                    double left=data.LaneXR6(index);
                    if(!Touches(tick,left,n.Width))continue;
                    if(n.Kind!=M11.Kind.Air||n.Role=="CC"||found!=null||groundRow<0||
                       from.Tick!=tick||from.LaneX!=left||from.Width!=n.Width||
                       data.Frame.Items[index].Reference?.Short.Kind!=Variant.AirUC)return false;
                    found=new(index,null);
                }
                return true;
            }
            if(!Clear(from.Tick)||to.Tick!=from.Tick&&!Clear(to.Tick))return null;
        }
        foreach(var path in book.Current){
            if(path.First>Math.Max(from.Tick,to.Tick))break;
            if(path.Id==groundPath||path.Last<Math.Min(from.Tick,to.Tick))continue;
            var head=path.Nodes[0];
            if(ArrowGlyph.Valid(path.Pen)){
                if(!Touches(head.Tick,head.LaneX,head.Width))continue;
                if(found!=null||path.IndependentR8||!SameSiteR8(from,head))return null;
                var moved=head.WithLaneR6(to.LaneX,to.Width) with{Tick=to.Tick};
                found=new(-1,path with{Nodes=[moved]});
            }else if(path.Pen is "airhold" or "line"){
                if(path.Pen=="airhold"?Touches(head.Tick,head.LaneX,head.Width):
                    head.Tick==from.Tick&&AirHeads110.KeyX(head.AxisX)==AirHeads110.KeyX(from.AxisX)||
                    head.Tick==to.Tick&&AirHeads110.KeyX(head.AxisX)==AirHeads110.KeyX(to.AxisX))return null;
            }else if(path.Pen is "tap" or "hold" or "slide"){
                for(int i=0;i<path.Nodes.Length;i++){
                    var cap=path.Nodes[i];
                    if(AirHeads110.GroundAnchor(path,i)&&Touches(cap.Tick,cap.LaneX,cap.Width))return null;
                }
            }
        }
        return found;
    }

    AirFollowerR8? FollowShortR8(int row,PenNode? precise,Request? request=null){
        if(!SingleFollowR8||row<0||road.Marked.Count!=0||road.Parts.Count!=0||
           StageRouter.Control.Selection is not [var index]||index!=row||road.Data is not {} data||
           (uint)row>=data.Frame.Items.Length||data.Frame.Items[row].Reference?.Short is not {} before||
           before.Type is <1 or >4)return null;
        if(precise==null&&request!=null&&StageRouter.Control.MoveTargetR8(data.Frame.Key,request,row) is {} after)
            precise=new PenNode(after.Tick,after.X,after.Width)
                .WithLaneR6(data.PreviewLaneR6(row,after.X,after.Width),after.Width);
        if(precise is not {} target)return null;
        var start=new PenNode(before.Tick,before.X,before.Width).WithLaneR6(data.LaneXR6(row),before.Width);
        return FindArrowR8(start,target,row);
    }

    InkPath[] FollowTailR8(InkPath[] put){
        if(!SingleFollowR8||put is not [var next]||next.Pen is not ("tap" or "hold" or "slide")||
           !road.Marked.Contains(next.Id)||StageRouter.Control.Selection.Length!=0||
           next.Nodes.Length>2&&road.Parts.Count!=0||
           book.Current.FirstOrDefault(p=>p.Id==next.Id) is not {} old||
           old.Pen!=next.Pen||old.Nodes.Length!=next.Nodes.Length)return put;
        // A single edit can move an EX head and its AIR-bearing tail. Include
        // both unambiguous followers in the same undoable path operation.
        var head=old.ExAnchor814&&next.ExAnchor814?
            FindArrowR8(old.Nodes[0],next.Nodes[0],groundPath:old.Id)?.Moved:null;
        var tail=AirHeads110.GroundAnchor(old,old.Nodes.Length-1)&&AirHeads110.GroundAnchor(next,next.Nodes.Length-1)?
            FindArrowR8(old.Nodes[^1],next.Nodes[^1],groundPath:old.Id)?.Moved:null;
        if(head==null)return tail==null?put:[next,tail];
        return tail==null||head.Id==tail.Id?[next,head]:[next,head,tail];
    }

    // A pair of writable native rows uses one controller operation. The
    // temporary second selection never leaks out to a later gesture.
    void ExecuteFollowR8(Request request,RevisionKey expected,int row,AirFollowerR8? follow){
        var control=StageRouter.Control;
        if(follow is not {Row:>=0}){control.Execute(expected,request);return;}
        control.SelectAt(expected,false,row,follow.Row);
        try{control.Execute(expected,request);}
        catch{
            if(session.Doc.View.Key==expected)control.SelectAt(expected,false,row);
            throw;
        }
    }

    void SaveFollowR8(AirFollowerR8? follow,PathBook.OffsetR6? offset,Action? saveAnchor){
        if(follow==null){
            if(offset!=null)book.SetOffsetR6(session,offset,saveAnchor);
            return;
        }
        PathBook.OffsetR6[]? offsets=offset==null?null:[offset];
        if(follow.Row>=0){
            if(offset==null)return; // Both integer sites are already in the native edit.
            var style=book.LanesR6.GetValueOrDefault(follow.Row);
            var items=session.Doc.View.Items;
            int units=checked(offset.Units+(items[offset.Row].X-items[follow.Row].X)*1_000_000);
            var pair=new PathBook.OffsetR6(follow.Row,units){Lean=style.Lean,Inverted=style.Inverted};
            offsets=offset.Row<follow.Row?[offset,pair]:[pair,offset];
        }
        book.Publish(session,saveAnchor==null?"edit":"follow",follow.Moved is {} arrow?[arrow]:[],[],offsets,saveAnchor);
    }
}
