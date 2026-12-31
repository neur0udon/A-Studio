using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // Only a captured editable object is allowed to follow the moving clock.
    // A brush, a box selection and a background click keep their old semantics.
    bool NoteDragR2=>roadGrab is {Button:MouseButton.Left} g&&
        (g.Hit!=null||g.Tool==WidthDrag110||g.Tool=="move-batch81"||g.Tool=="plain-r7"&&road.BatchR7||
            g.Tool is "path-move" or "path-grip"&&pathGrip!=null);
    bool dragEventR2,fromPlaybackR2;
    // Only an actual endpoint can change a stored stroke's length.
    // A body, standalone Action, intermediate vertex or batch still moves
    // as before. A locked AIR slice is a height edit, not a time edit.
    bool StretchingEnd=>roadGrab is {Button:MouseButton.Left,Tool:"path-grip"}&&
        pathGrip is {Node:>=0,ActionTick:null,Shape.Nodes.Length:>1} grip&&
        (grip.Node==0||grip.Node==grip.Shape.Nodes.Length-1);
    bool DrawingLength=>roadGrab is {Button:MouseButton.Left} g&&widthDraft81==null&&
        (g.Tool is "hold" or "slide"||StagedAirR3(g.Tool)&&trail?.Pen==g.Tool);
    bool CanScrollLength=>!Rolling&&sliceEdit==null&&sliceTick==null&&(StretchingEnd||DrawingLength);
    bool lengthScrolled;
    bool LengthPointer(PointerWheelEventArgs e){
        if(roadGrab is not {} g||e.Pointer!=g.Pointer||e.Timestamp<g.Stamp||
           !e.GetCurrentPoint(road).Properties.IsLeftButtonPressed)return false;
        if(e.Pointer.Captured!=road||!CanEditRoad||g.Key!=session.Doc.View.Key||
           dragSerialR2!=book.Serial||g.Scaling!=RenderScaling){
            DropRoadGrab();return false;
        }
        return true;
    }
    void RefreshLength(PointerWheelEventArgs e){
        // A wheel detent has no corresponding PointerMoved event. Sample
        // the new view now, keeping the press projection for the fixed end.
        if(!LengthPointer(e))return;
        moved110=lengthScrolled=true;
        freeDraw81=true;
        samplePlaneR2=road.Plane;
        lastYDragR2=e.GetPosition(road).Y;
        TrackRoad(e,false);
    }
    double? lastYDragR2;
    SightPlane? samplePlaneR2;
    int? dragSerialR2;
    bool MayStartLive110(PointerPressedEventArgs e){
        if(!Rolling||!CanPreviewRoad||RoadCaptured||overview.Dragging||book.Error!=null||batchArmed81!=null||
            roadTool is not ("select" or "width")||trail!=null||fillStart108!=null||
            e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift))return false;
        var pointer=e.GetCurrentPoint(road);
        if(pointer.Properties.PointerUpdateKind!=PointerUpdateKind.LeftButtonPressed||
            pointer.Properties.IsRightButtonPressed||pointer.Properties.IsMiddleButtonPressed)return false;
        var pick=PickRoad(road.Plane,pointer.Position,true);
        return pick.Grip!=null||pick.Hit is {Direct:true} n&&
               road.Data!.Frame.Items[n.Index].Reference!=null||pick.Hit==null&&pick.Body!=null;
    }
    void RoadDown(object? sender,PointerPressedEventArgs e){
        TrackClock813(e);
        if(!MayStartLive110(e)){BeginPointer110(sender,e);return;}
        DispatchDragR2(()=>BeginPointer110(sender,e));
        fromPlaybackR2=NoteDragR2;
        if(!fromPlaybackR2&&roadGrab is {Button:MouseButton.Left})DropRoadGrab();
    }

    // Keep the playback timer, song output and frame clock alive. The normal
    // controller checks focus, revision and mutability inside this one event.
    // Restore its playing mode even if an edit fails or loses capture.
    void DispatchDragR2(Action handler){
        if(!Rolling){handler();return;}
        int serial=book.Serial;
        var key=session.Doc.View.Key;
        dragEventR2=true;
        try{
            RefreshRoadContext();
            handler();
        }finally{
            dragEventR2=false;
            RefreshRoadContext();
            if(Rolling&&road.Data is {} data&&data.Frame.Key==session.Doc.View.Key&&
               data.Frame.Key.Document==key.Document&&(serial!=book.Serial||key!=data.Frame.Key)){
                if(startMark is {} origin&&origin.Frame==key)
                    startMark=origin with{Frame=data.Frame.Key};
                // Rebuild the hit index at the current instant, excluding it.
                // No chord is triggered by a mouse release.
                HitFrame(data,road.Tick,false);
            }
        }
    }
    void TrackRoad(PointerEventArgs e,bool release){
        if(!NoteDragR2){ContinuePointer110(e,release);return;}
        if(roadGrab is not {} held||held.Pointer!=e.Pointer||e.Timestamp<held.Stamp)return;
        if(dragSerialR2!=book.Serial||held.Key!=session.Doc.View.Key||!CanPreviewRoad){
            DropRoadGrab();return;
        }
        Point at=e.GetPosition(road);
        var delta=at-held.Start;
        if(release&&fromPlaybackR2&&!moved110&&delta.X*delta.X+delta.Y*delta.Y<4){
            DropRoadGrab();e.Handled=true;
            if(Rolling)PauseRoad();
            return;
        }
        // Sample the projection on pointer motion, not on timer callbacks.
        // A stationary pointer or a horizontal-only width adjustment cannot
        // silently stretch a note just because another beat has passed.
        if(lastYDragR2==null||Math.Abs(at.Y-lastYDragR2.Value)>=.5){
            lastYDragR2=at.Y;
            samplePlaneR2=road.Plane;
        }
        if(Rolling)DispatchDragR2(()=>ContinuePointer110(e,release));
        else ContinuePointer110(e,release);
    }
    double? movedLeft91;
    void ResetPointer110(){
        lengthScrolled=false;
        movedLeft91=null;
        dragSerialR2=null;lastYDragR2=null;samplePlaneR2=null;fromPlaybackR2=false;
    }
    double GhostLaneR6(int anchor,int width)=>movedLeft91??(roadGrab?.Hit is {} hit&&road.Data is {} data
        ?data.PreviewLaneR6(hit.Index,anchor,width):anchor);
    bool LiveMoveR2(RoadGrab grab,Point at,RoadHit hit,out ChartPoint target){
        var data=road.Data!;
        var note=hit.Node;
        double real=data.LaneXR6(hit.Index);
        int anchor=data.Frame.Items[hit.Index].X;
        bool extended=real<0||real+note.Width>16||Math.Floor(real)!=anchor;
        if(!extended&&(samplePlaneR2==null||samplePlaneR2==grab.Plane)){
            if(!PerspectiveGeometry.TryMove(grab.Plane,data.Grid,hit,grab.Start,at,session.Divisions,out target))return false;
            int lo=Math.Min(anchor,Math.Max(0,(int)Math.Ceiling(road.GridLeft108)));
            int hi=Math.Max(anchor,Math.Min(16,(int)Math.Floor(road.GridRight108))-(int)note.Width);
            target=new(target.Tick,Math.Clamp(target.Lane,lo,hi));
            return true;
        }
        int limit=16-(int)note.Width;
        var (dx,dt)=DragDelta(grab,at,note.Tick,note.Elevated?note.Height:0,(long)note.Tick);
        target=new((long)note.Tick+dt,Math.Clamp(anchor+dx,0,limit));
        return target.Tick>=0&&target.Tick<=DeskMotion.Limit;
    }

    // Only the selected Hold has horizontal handles. Its sustained line has
    // no key cap and is still picked by its centre when nothing is selected.
    static Rect HoldEndsR2(SightPlane p,PenNode n){
        var left=p.Project(n.Tick,n.LaneX,8);var right=p.Project(n.Tick,n.LaneX+n.Width,8);
        return new Rect(left.X,left.Y-7,Math.Max(1,right.X-left.X),14);
    }
    void DrawHoldEndsR2(DrawingContext g,SightPlane p){
        if(!road.Air||road.Marked.Count!=1||roadTool is not ("select" or "width")||
           !CanPreviewRoad||Rolling&&!NoteDragR2||RoadWheel||coords110!=null)return;
        var v=proposal is {Pen:"airhold"} preview?preview:
            book.Current.FirstOrDefault(k=>k.Pen=="airhold"&&road.Marked.Contains(k.Id));
        if(v==null)return;
        foreach(var n in v.Nodes){
            if(n.Tick<p.Start||n.Tick>p.Far)continue;
            var rect=HoldEndsR2(p,n);
            foreach(double side in new[]{-1d,1d}){
                double x=side<0?rect.Left:rect.Right;
                g.DrawLine(R2Row,new Point(x,rect.Top+2),new Point(x,rect.Bottom-2));
                g.DrawLine(R2Row,new Point(x,rect.Center.Y),new Point(x-side*Math.Min(rect.Width*.25,6),rect.Center.Y));
            }
        }
    }
}
