using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
namespace AStudio;

internal sealed partial class DesktopWindow {
    PathBook book=null!;
    InkPath? trail,proposal;
    PenNode? tip;
    Point? pathHover;
    string? pathBlock;
    sealed record Grip(InkPath Shape,int Node,int Edge,long? ActionTick=null);
    Grip? pathGrip;
    static string PenName(string pen)=>pen switch {
        "line"=>"Air Slide","crush"=>"Air Crush","airhold"=>"Air Hold","action"=>"Air Action","tap"=>"Tap","hold"=>"HOLD","slide"=>"SLIDE",_ when ArrowGlyph.Valid(pen)=>ArrowGlyph.Title(pen),_=>"线稿"
    };
    void OpenPaths(){
        batchArmed81=null;
        pendingMountR8=null;
        ClearSlice();
        SyncSkySettings108();
        book=new PathBook(session);
        road.ClearMarksR5();trail=null;pathGrip=null;
        AttachPaths();
    }
    string[]? lastTiming81;
    void AttachPaths(){
        if(target932!=null)RefreshTitle932();
        if(!ReferenceEquals(lastTiming81,book.TimingLines81)||lastTiming81==null||session.OverrideTiming81==null){
            lastTiming81=book.TimingLines81;
            var table=lastTiming81==null?null:TempoText81.Parse(lastTiming81);
            session.OverrideTiming81=table==null?null:ChartClock81(table);
            session.OverrideScroll813=table?.BaseBpm813!=null?new NoteScroll813(table):null;
        }
        if(road.Data is not {} data)return;
        data.UseTiming81(session.OverrideTiming81,session.OverrideScroll813);
        flatData?.UseTiming81(session.OverrideTiming81,session.OverrideScroll813);
        overview.InvalidateVisual();
        data.SetLanesR6(book.LanesR6);
        data.Attach(book.Current);
        data.DraftEnd=trail==null?0:Math.Min(DeskMotion.Limit,trail.Last+3840d);
        overview.Paths=book.Current;
        hits.Reset();road.InvalidateVisual();
    }
    void ClearPathGhost(){
        if(sliceTick==null&&pendingMountR8 is {Stroke:null})pendingMountR8=null;
        dragPiecesR5=null;movingR5=null;
        linkSource109=null;beatHint=null;proposal=null;tip=null;actionTip=null;pathHover=null;pathBlock=null;
        road.PlacementInfo=null;
    }
    void EndPath(){
        pendingMountR8=null;
        firstCrushR5=null;trail=null;ClearSlice();
        if(road.Data!=null)road.Data.DraftEnd=0;
    }
    void PathSave(string action,InkPath[] put,Guid[] remove)=>SavePaths81(action,put,remove,true);
    void SavePaths81(string action,InkPath[] put,Guid[] remove,bool follow,PathBook.OffsetR6[]? offsets=null){
        if(!CanEditRoad)throw new InvalidOperationException("请暂停播放后编辑。");
        if(follow&&action=="edit"&&remove.Length==0)put=FollowTailR8(put);
        // Every dependent native revision has to be durable before publishing
        // the next line operation, even if the autosave timer is still active.
        if(session.HasUnsaved||checkpoint.StorageFault)checkpoint.Flush();
        CloseArrowMenu();
        book.Publish(session,action,put,remove,offsets);
        EndPath();ResetPile();road.ClearMarksR5();
        StageRouter.Control.SelectAt(session.Doc.View.Key,false,[]);
        road.Data!.Selected.Clear();
        AttachPaths();ClearMark();RefreshRoad();
    }
    void SaveStage(){
        FlushCoord110();
        if(invalidCoord110&&coordCard110.IsVisible)
            throw new InvalidOperationException("请先修正属性栏内未保存的数字。");
        ApplyDelay();StoreSound813(true);
        book.RequireCurrent();
        checkpoint.Flush();
        try{WriteFile932(false);}
        catch(Exception ex)when(ex is not OutOfMemoryException){failure932=ex.Message;throw;}
    }
    string SavedText()=>write932!=null?"工作台已保存，正在写回 "+FileLabel932:
        PendingHead?"已保存，单个待续起点未成线。":target932!=null?"已保存 · "+FileLabel932:
        book.Current.Length==0?"工作台与历史已保存":$"已保存 · 含 {book.Current.Length} 条工程线稿";
    void HistoryStep(bool undo){
        FlushCoord110();
        CloseArrowMenu();
        if(fillStart108!=null){ClearFill108();return;}
        book.RequireCurrent();
        if(sliceTick!=null){
            ClearSlice();RefreshRoad();return;
        }
        if(undo&&PendingHead){
            EndPath();RefreshRoad();return;
        }
        if(undo?!book.CanUndo:!book.CanRedo)return;
        EndPath();
        var prior=coords110;
        if(book.PathFirst(undo))PathSave(undo?"undo":"redo",[],[]);
        else StageCommit(new(undo?EditKind.Undo:EditKind.Redo),session.Doc.View.Key);
        RestorePathCardR5(prior);
    }
    void SelectPath(InkPath v,bool detail=false){
        StagedSelection([]);road.Marked.Add(v.Id);
        RefreshRoadTools();road.InvalidateVisual();
        if(detail)RoadReport($"{(v.Ex?"EX ":"")}{PenName(v.Pen)}  ·  {v.First} 到 {v.Last} t  ·  {v.Nodes.Length} 节点  ·  工程线稿");
    }
    static string? PathConflict(InkPath v){
        foreach(var n in v.Nodes)
            if(n.Width<(v.Pen=="line"?0:1)||n.Width>16||n.X<0||n.X>16-n.Width||
               Math.Abs(n.AxisX)>1024||n.Tick<0||n.Tick>DeskMotion.Limit)
                return "超出轨道或时间范围。";
        return null;
    }
    PenNode? GetNode(SightPlane p,string pen,Point at){
        if(IsSky(pen)&&!road.Air)return null;
        if(StagedAirR3(pen))return !Rolling&&sliceTick is long locked?AirPositionR3(p,pen,at,locked):null;
        if(SnapBrush110(p,road.Data!,at,pen,IsSky(pen)?8:0,out var s))
            return new(s.Tick,BrushLeft813(p,at,s),roadWidth);
        return null;
    }
    InkPath BeginPath(string pen,PenNode n)=>new(Guid.NewGuid(),pen,exEnabled&&!IsSky(pen),[n]);
    void PreviewPath(SightPlane p,string pen,Point at,Point? down=null,PenNode? pinnedR3=null,SightPlane? pressed=null){
        if(pen=="action"){PreviewAction(p,at);return;}
        if(StagedAirR3(pen)){
            if(sliceTick==null){PreviewFloorR3(p,pen,at);return;}
        }
        var spot=pinnedR3??GetNode(p,pen,at);
        if(Rolling&&pathHover==at&&spot!=null&&tip==spot&&proposal?.Pen==pen)return;
        ClearPathGhost();pathHover=at;
        if(spot is not {} n){pathBlock="请选择网格内的落点。";return;}
        var drawing=trail;
        if(!StagedAirR3(pen)&&drawing==null&&down is {} start&&
           (Math.Abs(start.Y-at.Y)>4||pressed is {} origin&&origin.Start!=p.Start)){
            if(GetNode(pressed??p,pen,start) is not {} head){pathBlock="请从网格内起笔。";return;}
            if(head.Tick<n.Tick)drawing=BeginPath(pen,head);
            else if(n.Tick<head.Tick){drawing=BeginPath(pen,n);n=head;}
        }
        if(drawing is {} line&&(pen is "hold" or "airhold")){
            if(widthDraft81 is {} size&&line.Nodes.Length==1)
                drawing=line with{Nodes=[size with{Tick=line.First}]};
            else n=n with{X=line.Nodes[0].X,Width=line.Nodes[0].Width,CenterX=line.Nodes[0].CenterX};
        }
        tip=n;
        road.PlacementInfo=PlanePen109(pen)&&!Rolling?
            $"{BrushX813(n.AxisX)}  ·  Z{AirUnits110.Number(n.HeightZ)}  ·  {n.Tick} t":
            $"{BrushX813(n.AxisX)}  ·  {n.Tick} t";
        if(StagedAirR3(pen)&&PlaneProblem813(n) is {} problem){
            pathBlock=problem;cachedBar110=null;
            if(!Rolling&&!checkpoint.StorageFault)RoadReport(problem,true);
            return;
        }
        if(sliceTick is long stamp&&stageReadout.Foreground==Amber&&!checkpoint.StorageFault)
            RoadReport(sliceEdit!=null?$"{PenName(pen)} · {stamp} t · 选 X 和高度 Z":AirPromptR3());
        if(sliceEdit is {} original){PreviewSliceChange(original,n);return;}
        if(sliceTick!=null&&StagedAirR3(pen))seedR3=n;
        if(drawing!=null&&!CornerR5.Follows(pen,drawing.Last,n.Tick)){pathBlock=CornerR5.OrderHint(pen);return;}
        if(drawing!=null)n=n with{Curve=CurveFor(pen)};
        proposal=drawing==null?BeginPath(pen,n):drawing with{Nodes=[..drawing.Nodes,n]};
        proposal=NewPointsR7(proposal);
        if(!book.Contains(proposal.Id)||firstCrushR5?.Id==proposal.Id)proposal=SharedCaps813.Draft(book.Current,proposal);
        CheckStroke813(drawing,proposal);
    }
    void CheckStroke813(InkPath? before,InkPath next){
        pathBlock=PathConflict(next)??road.Grid91.Change(before,next);
        if(pathBlock!=null||before==null||Center813.PathChange(before,next) is not {} issue)return;
        pathBlock=issue;cachedBar110=null;
        if(!Rolling&&!checkpoint.StorageFault)RoadReport(issue,true);
    }
    void DrawGesture(RoadGrab grab,Point at,bool release){
        if(grab.Tool=="action"){ActionGesture(grab,at,release);return;}
        if(StagedAirR3(grab.Tool)&&sliceTick==null){BeatGestureR3(grab,at,release);return;}
        PreviewPath(lengthScrolled?road.Plane:grab.Plane,grab.Tool,at,widthDraft81==null?grab.Start:null,widthDraft81,grab.Plane);
        road.InvalidateVisual();
        if(!release)return;
        var next=proposal;string? block=pathBlock;
        DropRoadGrab();
        if(block!=null||next==null){RoadReport(block??"未落笔。",true);return;}
        if(sliceEdit is {} edit){ApplySliceChange(edit,next);return;}
        CommitStroke109(next);
    }
    void CommitStroke109(InkPath next){
        next=NewPointsR7(next);
        if(road.Grid91.Change(trail?.Id==next.Id?trail:null,next) is {} bounds){RoadReport(bounds,true);return;}
        if(trail is {} previous&&previous.Id==next.Id&&Center813.PathChange(previous,next) is {} issue){
            RoadReport(issue,true);return;
        }
        BindMountR8(next);
        if(StagedAirR3(next.Pen))ClearSlice();
        if(next.Nodes.Length==1&&next.Pen!="crush"){
            StagedSelection([]);trail=next;
        }else{
            if(next.Pen is "line" or "airhold")next=next with{Actions=next.Actions??[]};
            bool firstCrush=trail==null&&next.Pen=="crush"&&next.Nodes.Length==1;
            PathSave("edit",MountedStrokeR8(next),[]);
            next=book.Saved813(next);
            // PathSave ends the current gesture. A one-point Crush is durable,
            // but still needs the second click pair to become a line.
            if(firstCrush)firstCrushR5=trail=next;
            // Each segment is already in history. Finishing only releases the pen.
            else if(next.Pen=="slide"&&roadTool=="slide")trail=next;
        }
        road.Data!.DraftEnd=trail==null?0:Math.Min(DeskMotion.Limit,trail.Last+3840d);
        RefreshRoad();
    }
    static Rect NodePick108(SightPlane p,InkPath path,int i){
        var rect=PreviewSurface.InkBox(p,path.Pen,path.Nodes[i]);
        if(path.Pen is "line" or "airhold"){
            double size=Math.Clamp(11*p.Scale(path.Nodes[i].Tick),7,11);
            var xy=p.Project(path.Nodes[i].Tick,path.Nodes[i].AxisX,path.Nodes[i].HeightZ);
            return new Rect(xy.X-size,xy.Y-size,2*size,2*size);
        }
        return rect;
    }
    Grip? PathAt(SightPlane p,Point at)=>PickRoad(p,at,false).Grip;
    // Only compare distances within one path. Which path is on top is decided
    // by the render passes in PickRoad, independent of the previous selection.
    Grip? GripAtR6(SightPlane p,Point at,InkPath path,bool handles,out bool controlOnly){
        controlOnly=false;
        Grip? best=null;double distance=double.MaxValue;
        Grip? control=null;double controlDistance=double.MaxValue;
        int start=0,end=path.Nodes.Length;
        while(start<end){
            int mid=start+(end-start)/2;
            if(path.Nodes[mid].Tick<p.Start)start=mid+1;else end=mid;
        }
        double far=p.Far;
        for(int i=start;i<path.Nodes.Length;i++){
            var n=path.Nodes[i];
            if(n.Tick>far)break;
            double dx;
            int edge;
            if(AirDiagonal.Project(p,path.Pen,n,out var diagonal)){
                if(!diagonal.Hit(at,out edge,out dx))continue;
            }else{
                var rect=NodePick108(p,path,i);
                if(path.Pen=="airhold"&&road.Marked.Contains(path.Id)&&roadTool is "select" or "width"){
                    var ends=HoldEndsR2(p,n);
                    double rim=Math.Min(7,ends.Width*.225);
                    if(at.Y>=ends.Top&&at.Y<=ends.Bottom&&
                       (Math.Abs(at.X-ends.Left)<=rim||Math.Abs(at.X-ends.Right)<=rim)){
                        edge=at.X<ends.Center.X?-1:1;
                        dx=Math.Abs(at.Y-ends.Center.Y);
                        if(best==null||dx<distance){
                            best=new(path,i,edge);distance=dx;
                        }
                        continue;
                    }
                }
                double margin=Math.Max(0,((path.Pen=="tap"?14:9)-rect.Height)*.5);
                var tip=path.Pen is "tap" or "hold" or "slide"
                    ?p.FacePoint91(at,rect.Center.Y,p.Scale(n.Tick),rect.Height):at;
                if(tip.X<rect.X||tip.X>=rect.Right||tip.Y<rect.Top-margin||tip.Y>rect.Bottom+margin)continue;
                dx=Math.Abs(at.Y-rect.Center.Y);
                double band=Math.Min(7,(path.Pen=="tap"?.235:.225)*rect.Width);
                edge=path.Pen is "line" or "airhold"?0:tip.X-rect.X<=band?-1:rect.Right-tip.X<=band?1:0;
            }
            // A nearby control without a painted key must never hide the
            // visible head or tail of this very same path.
            if(!handles&&(path.Pen=="slide"||path.Pen=="hold")&&
               (i==0&&path.SharedHead813||n.Guide&&
                !(i==path.Nodes.Length-1&&road.Air&&road.Data!.Combo.HasAirTail814(path)))){
                if(dx<=controlDistance){control=new(path,i,edge);controlDistance=dx;}
                continue;
            }
            if(best!=null&&dx>distance)continue;
            best=new(path,i,edge);distance=dx;
        }
        FindAction(p,at,path,ref best,ref distance);
        controlOnly=best==null&&control!=null;
        return best??control;
    }
    static bool VaryingPlane108(InkPath shape){
        if(shape.Pen=="line")return true;
        if(shape.Pen=="crush")
            foreach(var n in shape.Nodes)if(n.HeightZ!=8||n.CenterX!=null)return true;
        return false;
    }

    static double SkyLevel108(InkPath shape,double tick){
        var nodes=shape.Nodes;
        int lo=CornerR5.End(nodes,tick);
        if(lo<1)return nodes[0].HeightZ;
        var a=nodes[lo-1];var b=nodes[lo];
        double t=PenCurve.OnPath813(a,b,PenCurve.Kind(shape.Pen,b),CornerR5.Ratio(a,b,tick)).Z;
        return a.HeightZ+(b.HeightZ-a.HeightZ)*t;
    }

    // Screen Y can turn back on a descending stroke. Test each visible
    // segment in screen space, keeping both coordinates throughout. For
    // Actions allow the complete key width, as on level slides.
    static bool SkyContact108(InkPath path,SightPlane p,Point at,bool action,out double position)=>
        ContactR5(path,p,at,action,out position,out _,out _);
    static bool ContactR5(InkPath path,SightPlane p,Point at,bool action,out double position,out int hitEnd,out double hitHeight){
        hitEnd=-1;hitHeight=0;
        var nodes=path.Nodes;
        double best=double.PositiveInfinity,when=0;
        int lo=1,hi=nodes.Length;
        while(lo<hi){
            int m=(lo+hi)/2;
            if(nodes[m].Tick<p.Start)lo=m+1;else hi=m;
        }
        Span<double> knots=stackalloc double[PenCurve.MaxSamples813];
        for(int i=lo;i<nodes.Length&&nodes[i-1].Tick<=p.Far;i++){
            var a=nodes[i-1];var b=nodes[i];
            double start=Math.Max(a.Tick,p.Start),end=Math.Min(b.Tick,p.Far);
            bool same=a.Tick==b.Tick&&CornerR5.Spatial(path.Pen);
            if(start>end||start==end&&!same||same&&p.Passed(a.Tick))continue;
            double low=Math.Min(a.HeightZ,b.HeightZ),high=Math.Max(a.HeightZ,b.HeightZ);
            if(PenCurve.CanOvershoot813(b.Curve)){low=0;high=Math.Max(8,high);}
            if(at.Y>Math.Max(p.Project(start,8,low).Y,p.Project(end,8,low).Y)+8||
               at.Y<Math.Min(p.Project(start,8,high).Y,p.Project(end,8,high).Y)-8)continue;
            double loU=same?0:CornerR5.Ratio(a,b,start),hiU=same?1:CornerR5.Ratio(a,b,end);
            int kind=PenCurve.Kind(path.Pen,b);
            double Time(double u)=>a.Tick+(b.Tick-a.Tick)*u;
            double Score(double u){
                var (t,h)=PenCurve.OnPath813(a,b,kind,u);
                double tick=Time(u);
                double width=a.Width+(b.Width-a.Width)*t;
                var q=p.Project(tick,a.AxisX+(b.AxisX-a.AxisX)*t,a.HeightZ+(b.HeightZ-a.HeightZ)*h);
                double dx=at.X-q.X,dy=at.Y-q.Y;
                if(!action||path.Pen=="line")return dx*dx+dy*dy;
                double outside=Math.Max(0,Math.Abs(dx)-width*p.Across*p.Scale(tick)/32);
                return dy*dy+outside*outside+dx*dx*1e-6;
            }
            // First bracket the nearest point. Refine on the real curve
            // so that perspective and tempo boundaries cannot bias the tick.
            int n=b.Curve!=0?32:16;
            if(kind>=8)n=PenCurve.Grid813(knots,kind,loU,hiU,kind>=28?144:80)-1;
            else for(int k=0;k<=n;k++)knots[k]=loU+(hiU-loU)*k/n;
            double local=double.PositiveInfinity;
            int j=0;
            for(int k=0;k<=n;k++){
                double score=Score(knots[k]);
                if(score<local){local=score;j=k;}
            }
            double left=knots[Math.Max(0,j-1)],right=knots[Math.Min(n,j+1)];
            double near=knots[j];
            for(int k=0;k<26;k++){
                double d=(right-left)/3;
                double u=left+d,v=right-d;
                double du=Score(u),dv=Score(v);
                if(du<local){local=du;near=u;}
                if(dv<local){local=dv;near=v;}
                if(du<dv)right=v;else left=u;
            }
            if(local<best){
                best=local;when=Time(near);hitEnd=i;
                hitHeight=a.HeightZ+(b.HeightZ-a.HeightZ)*PenCurve.OnPath813(a,b,kind,near).Z;
            }
        }
        position=when;
        double tolerance=Math.Max(6,7*p.Scale(when));
        return best<=tolerance*tolerance;
    }

    long SkySnap108(InkPath path,SightPlane p,Point at){
        // A node's cap extends upward from its timing line. Include it
        // even when a non-grid tick was imported under another subdivision.
        var nodes=path.Nodes;
        for(int i=nodes.Length-1;i>0;i--){
            var n=nodes[i];
            if(n.Tick<p.Start)break;
            if(n.Tick<=p.Far&&NodePick108(p,path,i).Contains(at))return n.Tick;
        }
        if(!SkyContact108(path,p,at,true,out var t))return -1;
        var tick=road.Data!.Grid.Snap(t,session.Divisions);
        return tick>=p.Start&&tick<=p.Far?tick:-1;
    }

    static bool BodyContainsR6(SightPlane p,Point at,InkPath v){
        if(v.Nodes.Length<2)return false;
        if(CornerR5.Spatial(v.Pen))return SkyContact108(v,p,at,false,out _);
        if(!PerspectiveGeometry.TryPoint(p,at,v.Sky?8:0,out var time,out _)||
           time<=v.First||time>=v.Last)return false;
        int i=CornerR5.End(v.Nodes,time);
        if(i<=0||i>=v.Nodes.Length)return false;
        var a=v.Nodes[i-1];var b=v.Nodes[i];
        double t=PenCurve.OnPath813(a,b,b.Curve,(time-a.Tick)/(b.Tick-a.Tick)).X;
        double x=a.LaneX+t*(b.LaneX-a.LaneX),width=a.Width+t*(b.Width-a.Width);
        return v.Sky?Math.Abs(at.X-p.Project(time,x+width*.5).X)<=Math.Max(6,7*p.Scale(time)):
            at.X>=p.Project(time,x).X&&at.X<p.Project(time,x+width).X;
    }
    void BoxPaths(SightPlane p,Rect box){
        if(box.Width<3&&box.Height<3)return;
        foreach(var v in book.Current){
            if(v.First>p.Far)break;
            if(v.Last<p.Start||v.Sky&&!road.Air)continue;
            if(v.Nodes.Any(n=>n.Tick>=p.Start&&n.Tick<=p.Far&&
                (AirDiagonal.Project(p,v.Pen,n,out var diagonal)?diagonal.Intersects(box):
                    PreviewSurface.InkBox(p,v.Pen,n).Intersects(box))))
                road.Marked.Add(v.Id);
        }
        FinishBoxSelection();
    }
    void FinishBoxSelection(){
        // StagedSelection clears the old batch before the editable paths
        // have been added. Count both sources once the rectangle is complete.
        road.BatchR7=BatchCountR7()>1;
        RefreshRoadTools();road.InvalidateVisual();
    }
    void PaintPathOverlay(DrawingContext g,SightPlane p){
        if(!CanPreviewRoad||RoadWheel)return;
        PaintSkySlice(g,p);
        if(linkSource109 is {} source&&!Rolling){
            g.DrawRectangle(null,SkyPin109,source.Inflate(1.8),2,2);
            if(tip is {} dest)g.DrawLine(SkyPin109,source.Center,p.Project(dest.Tick,dest.AxisX,8));
        }
        if(PendingHead&&trail is {} start&&!p.Passed(start.First)&&start.First<=p.Far&&
            !(proposal?.Id==start.Id?proposal.SharedHead813:start.SharedHead813)){
            if(start.Pen=="line"&&proposal==null){
                var node=start.Nodes[0];
                g.DrawEllipse(SkyAccent109,null,p.Project(node.Tick,node.AxisX,node.HeightZ),3,3);
            }else if(start.CrushInterval!=0)PreviewSurface.PaintVertex(g,p,start.Pen,start.Ex,start.Nodes[0],0,false,true);
        }
        if(ChoosingBeatR3&&beatHint!=null&&pathBlock!=null)return;
        if(pathBlock!=null&&tip is {} bad){
            if(bad.Width==0&&bad.Tick>=p.Start&&bad.Tick<=p.Far){
                var axis=p.Project(bad.Tick,bad.AxisX,bad.HeightZ);
                g.DrawEllipse(BadHint,RoadBad,axis,5,5);
                g.DrawLine(RoadBad,axis-new Vector(4,-4),axis+new Vector(4,-4));return;
            }
            if(bad.X<0||bad.X>=16||bad.Width<1||bad.Tick<p.Start||bad.Tick>p.Far)return;
            var slot=PreviewSurface.InkBox(p,pathGrip?.Shape.Pen??sliceEdit?.Shape.Pen??roadTool,bad with{Width=Math.Min(16-bad.X,bad.Width)});
            g.DrawRectangle(BadHint,RoadBad,slot,2,2);
            g.DrawLine(RoadBad,slot.BottomLeft,slot.TopRight);return;
        }
        if(movingR5!=null||fieldGhostR5!=null){PaintMovingR5(g,p);return;}
        if(proposal is not {} view)return;
        bool solidTrail=view.Pen is "line" or "crush"&&view.Nodes.Length>1&&actionTip==null&&VaryingPlane108(view);
        using var ghost=g.PushOpacity(solidTrail?.64:.54);
        if(actionTip is long act){PreviewSurface.PaintAction(g,p,view,act,true);return;}
        if(view.Nodes.Length==1&&view.SharedHead813)return;
        if(view.Nodes.Length==1&&view.CrushInterval==null)PreviewSurface.PaintVertex(g,p,view.Pen,view.Ex,view.Nodes[0],0,false,true,
            seconds:ArrowGlyph.Valid(view.Pen)?road.ArrowPreviewTime(p):null,inverted:view.Inverted);
        else{
            int a=0,b=0,c=0,d=0;
            if(pathGrip==null&&sliceEdit==null&&trail is {Pen:"slide",Nodes.Length:>=2} saved&&
               view.Id==saved.Id&&view.Nodes.Length==saved.Nodes.Length+1){
                // Keep the incoming strip's material at a join, without a second head.
                int last=view.Nodes.Length-1;
                road.PathSection(g,p,view,last,true);
                PreviewSurface.PaintVertex(g,p,view.Pen,view.Ex,view.Nodes[last],last,true,true);
                return;
            }
            if(pathGrip==null&&sliceEdit==null&&view.Nodes.Length>2&&view.CrushInterval==null)view=view with{Ex=false,TapEffectR8=null,Nodes=view.Nodes[^2..]};
            if(solidTrail){
                road.DrawInk(g,p,view,true,ref a,ref b,ref c,ref d,paintCaps:false);
                using var veil=g.PushOpacity(.60);
                road.DrawInk(g,p,view,true,ref a,ref b,ref c,ref d,paintBody:false);
            }else road.DrawInk(g,p,view,true,ref a,ref b,ref c,ref d);
        }
    }
}
