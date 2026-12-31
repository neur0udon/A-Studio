using Avalonia;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // A floor sample has only a tentative time. A time lock has a seed for
    // the inspector, but cannot publish a point. Only a later gesture may.
    static bool StagedAirR3(string tool)=>tool is "line" or "airhold" or "crush";
    PenNode? seedR3;
    bool ChoosingBeatR3=>StagedAirR3(roadTool)&&sliceTick==null&&sliceEdit==null;
    bool FixedSliceR3=>sliceTick!=null&&sliceEdit==null&&!PlanePen109(roadTool)&&StagedAirR3(roadTool);
    string AirPromptR3(){
        string step=trail==null?"起点":trail.Nodes.Length==1?"终点":"续点";
        if(sliceTick is not long t)
            return $"{PenName(roadTool)} · {step}选拍 · 左键锁定"+(trail!=null?" · 右拖取消":"");
        string action=PlanePen109(roadTool)?"选择 X / Z":roadTool=="airhold"&&trail!=null?"确认同轨尾端":"选择 X · Z8";
        return $"{step} {t} t · {action} · 右键返回";
    }
    PenNode? AirFloorR3(SightPlane p,string pen,Point at){
        if(!road.Air||road.Data is not {} data||!double.IsFinite(at.X+at.Y))return null;
        bool free=PlanePen109(pen);
        double depth=PerspectiveGeometry.AtY(p,at.Y,0);
        double left=p.Project(depth,0).X,right=p.Project(depth,16).X;
        double x0=free?Math.Min(left,p.Project(depth,road.GridLeft108).X):left;
        double x1=free?Math.Max(right,p.Project(depth,road.GridRight108).X):right;
        if(at.X<x0-.75||at.X>x1+.75)return null;
        var check=new Point(Math.Clamp(at.X,left,right-.001),at.Y);
        if(!FloorSnapR2(p,data,check,false,out var floor))return null;
        long tick=floor.Tick;
        // A Hold extension may only choose time. Share its real position with
        // the floor guide, the readout, the locked grid and the pending line.
        if(pen=="airhold"&&trail is {Pen:"airhold"} hold)
            return hold.Nodes[0] with{Tick=tick};
        if(!free)return new(tick,BrushLeft813(p,at,floor),roadWidth);
        var a=p.Project(tick,road.GridLeft108,road.GridBase108);
        var b=p.Project(tick,road.GridRight108,road.GridBase108);
        return PickSlice110(p,new(Math.Clamp(at.X,a.X,b.X),a.Y),tick);
    }
    PenNode? AirPositionR3(SightPlane p,string pen,Point at,long tick){
        if(!road.Air||tick<p.Start||tick>p.Far||!double.IsFinite(at.X+at.Y))return null;
        if(PlanePen109(pen)){
            var point=PickSlice110(p,at,tick);
            return pen=="line"&&point is {} line?SlideEdge813(line):point;
        }
        var a=p.Project(tick,0);
        var b=p.Project(tick,16,8);
        double cell=(b.X-a.X)/16;
        double pad=Math.Min(5,cell*.48);
        if(cell<=0||at.X<a.X-pad||at.X>b.X+pad||at.Y<b.Y-pad||at.Y>a.Y+pad)return null;
        if(pen=="airhold"&&trail is {} hold)return hold.Nodes[0] with{Tick=tick};
        if(joinedR6 is {} joined&&Math.Abs((at.X-a.X)/cell-joined.AxisX)<.45)return joined;
        int width=seedR3?.Width??roadWidth;
        double raw=(at.X-a.X)/cell;
        return road.FloorLeft91(raw,width) is int left?new(tick,left,width):null;
    }
    void PreviewFloorR3(SightPlane p,string pen,Point at){
        if(!road.Air){ClearPathGhost();return;}
        var next=AirFloorR3(p,pen,at);
        if(Rolling&&pathHover==at&&beatHint!=null&&next==tip)return;
        ClearPathGhost();
        pathHover=at;
        if(next is not {} floor)return;
        beatHint=floor.Tick;tip=floor;
        road.PlacementInfo=$"选拍  ·  {floor.Tick} t";
        if(trail is not {} prior)return;
        if(!CornerR5.Follows(pen,prior.Last,floor.Tick)){
            pathBlock=CornerR5.OrderHint(pen);
            return;
        }
        // Stretch the previous point in time. Until the beat is locked,
        // moving across the road does not change the previous X or height.
        var end=prior.Nodes[^1] with{Tick=floor.Tick,Curve=CurveFor(pen)};
        if(pen=="line")end=PenNode.Line(end.Tick,end.AxisX,end.HeightZ,CurveFor(pen));
        if(pen=="crush"&&!PlanePen109(pen))
            end=new PenNode(floor.Tick,0,roadWidth){Curve=CurveFor(pen)}.AtCenter(prior.Nodes[^1].LaneX+roadWidth*.5,roadWidth);
        proposal=NewPointsR7(prior with{Nodes=[..prior.Nodes,end]});
    }
    void LockBeatR3(string pen,PenNode point,bool joined=false){
        if(!CanEditRoad||!road.Air||pen!=roadTool||!StagedAirR3(pen)||
           sliceTick!=null||point.Tick<road.Plane.Start||point.Tick>road.Plane.Far||
           trail is {} prior&&(prior.Pen!=pen||!CornerR5.Follows(pen,prior.Last,point.Tick)))return;
        ClearBrushHover();
        cachedBar110=null;
        if(pen=="airhold"&&trail is {} hold)point=hold.Nodes[0] with{Tick=point.Tick};
        if(pen=="line"&&!joined)point=SlideEdge813(point);
        sliceTick=point.Tick;
        joinedR6=joined?point:null;
        seedR3=tip=point;
        road.PlacementInfo=$"{point.Tick} t";
        RefreshRoad();
    }
    void BeatGestureR3(RoadGrab grab,Point at,bool release){
        // A button press may drift over several small, distant rows. The
        // first click always locks the highlighted row at press, never an
        // inferred height or a new row underneath the release position.
        if(lengthScrolled)PreviewFloorR3(road.Plane,grab.Tool,at);
        else PreviewFloorR3(grab.Plane,grab.Tool,grab.Start);
        road.InvalidateVisual();
        if(!release)return;
        var floor=tip;var why=pathBlock;
        DropRoadGrab();
        if(why!=null||floor==null){RoadReport(why??"请点地面的目标拍线。",true);return;}
        LockBeatR3(grab.Tool,floor.Value);
    }
    AirBar110? CandidateBarR3(){
        if(!StagedAirR3(roadTool)||sliceEdit!=null||pathBlock!=null)return null;
        if((sliceTick!=null?seedR3:beatHint!=null?tip:null) is not {} point)return null;
        if(trail is {} previous){
            if(!CornerR5.Follows(roadTool,previous.Last,point.Tick))return null;
            var end=point with{Curve=CurveFor(roadTool)};
            return BarFor110(NewPointsR7(previous with{Nodes=[..previous.Nodes,end]}));
        }
        return BarFor110(NewPointsR7(new InkPath(Guid.Empty,roadTool,false,[point])));
    }
    static readonly Pen FloorAxisR3=new(Brush("#C599B5FF"),1.6);
    void PaintFloorAimR3(DrawingContext g,SightPlane p){
        if(!ChoosingBeatR3||beatHint is not long t||tip is not {} cursor||cursor.Tick!=t)return;
        double x=cursor.AxisX;
        var a=p.Project(t,x);
        if(floorStamp814?.Lane!=x)g.DrawLine(FloorAxisR3,p.Project(p.Start,x),p.Project(p.Far,x));
        g.DrawEllipse(FootShadowR2.Brush,R2Anchor,a,4.5,4.5);
        g.DrawEllipse(FootLineR2.Brush,null,a,2.25,2.25);
    }
    Rect ActiveSectionR3(SightPlane p){
        if(sliceTick is not long t||t<p.Start||t>p.Far)return default;
        return FixedSliceR3?new Rect(p.Project(t,0,8),p.Project(t,16)):
            new Rect(p.Project(t,road.GridLeft108,road.GridTop108),p.Project(t,road.GridRight108,road.GridBase108));
    }
    bool DrawingAirR3=>CanPreviewRoad&&road.Air&&StagedAirR3(roadTool)&&sliceEdit==null;
    bool RefreshLockedR3(){
        if(!DrawingAirR3||RoadCaptured||coords110!=null||sliceTick is not long tick||seedR3 is not {} last)return false;
        // Frames move the section under the pointer. Re-project the selected
        // coordinates, without sampling a new position from a stationary mouse.
        var p=road.Plane;
        if(tick<p.Start||tick>p.Far)ClearPathGhost();
        else if(tip!=last||proposal==null||pathBlock!=null)
            PreviewPath(p,roadTool,aim??p.Project(tick,last.AxisX,last.HeightZ),pinnedR3:last);
        return true;
    }
    bool IsActionOwnerR3(InkPath v)=>v.Pen is "line" or "airhold"&&road.Air&&
        road.Parts.Count<=1&&road.Marked.Count==1&&road.Marked.Contains(v.Id)&&StageRouter.Control.Selection.Length==0;
    InkPath? ActionOwnerR3()=>road.Marked.Count==1?book.Current.FirstOrDefault(IsActionOwnerR3):null;
    const string SelectForActionR3="请先单击选中一条 Air Slide 或 Air Hold。";
    void ChooseForActionR3(SightPlane p,Point at){
        var pick=PickRoad(p,at,false);
        var parent=pick.Grip?.Shape??pick.Body;
        if(parent is not {Pen:"line" or "airhold"}){RoadReport(SelectForActionR3,true);return;}
        cachedBar110=null;
        SelectPath(parent);
        RoadReport($"已选 {PenName(parent.Pen)} · 再点地面拍线添加 Action");
    }
}
