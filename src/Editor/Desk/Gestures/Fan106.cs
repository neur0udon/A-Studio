using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;

namespace AStudio;

internal sealed partial class DesktopWindow {
    const int OpenDelayR7=350;
    readonly DispatcherTimer wheelTimerR7=new(){Interval=TimeSpan.FromMilliseconds(16)};
    readonly record struct WheelFrameR7(WheelPageR7 Page,Point Center,int Root,int Sky);
    WheelFrameR7 wheelFrameR7;
    int detailSlot=-1,hotR7=-1;
    Point wheelCursorR7,wheelAnchorR7;
    WheelPageR7? waitingR7;
    ulong hoverStampR7;
    long hoverSinceR7;
    bool waitForMotionR8,warpedR8;
    double HoverElapsedR7=>Stopwatch.GetElapsedTime(hoverSinceR7).TotalMilliseconds;

    void ResetWheelR7(){
        wheelTimerR7.Stop();
        hotR7=-1;waitingR7=null;waitForMotionR8=warpedR8=false;
    }
    void StartWheelR7(RoadGrab grab){
        ResetWheelR7();
        wheelFrameR7=new(WheelPageR7.Main,grab.Hub,-1,-1);
        wheelCursorR7=wheelAnchorR7=grab.Start;
    }

    void StepWheelR7(object? sender,EventArgs e){
        if(!RoadWheel||roadGrab is not {} g||cancelTrailR5!=null){ResetWheelR7();return;}
        if(!IsActive||closed||modal||g.Pointer.Captured!=road||g.Scaling!=RenderScaling||
           g.Key!=session.Doc.View.Key||g.Key!=road.Data?.Frame.Key){
            DropRoadGrab();return;
        }
        if(waitingR7 is {} next&&HoverElapsedR7>=OpenDelayR7)EnterWheelR7(g,next);
        if(waitingR7==null)wheelTimerR7.Stop();
        road.InvalidateVisual();
    }
    void EnterWheelR7(RoadGrab grab,WheelPageR7 page){
        // Swap atomically. All descendants have the very same clamped hub,
        // regardless of where the last sector was selected.
        wheelFrameR7=new(page,grab.Hub,roadSlot,skySlot);
        wheelTimerR7.Stop();waitingR7=null;hotR7=detailSlot=-1;
        wheelAnchorR7=wheelCursorR7;waitForMotionR8=true;
        warpedR8=CenterWheelMouse(grab);
        if(warpedR8)wheelCursorR7=grab.Hub;
        road.InvalidateVisual();
    }
    void LocateSector(RoadGrab grab,Point at,ulong stamp,bool release){
        // A delayed move may cross the deadline on its way to another
        // sector. Only promote the item that is still under the pointer.
        // A release commits the visible sector. Never navigate on release
        // when the next tick of the dispatcher has not arrived yet.
        if(!release&&waitingR7 is {} page&&stamp>=hoverStampR7&&stamp-hoverStampR7>=OpenDelayR7&&
            WheelPaint.PickR7(wheelFrameR7.Page,grab.Hub,at,grab.Radius)==hotR7){
            wheelCursorR7=at;
            EnterWheelR7(grab,page);
            return;
        }
        var delta=at-grab.Hub;
        double distance=double.Hypot(delta.X,delta.Y);
        bool atCenter=distance<=grab.Radius*RingGeometry.CancelRatio+1e-7;
        bool outside=distance>grab.Radius+1e-7;
        if(warpedR8){
            // Reject stale packets between SetCursorPos and the hub event.
            // A coalesced first movement from the new hub is also valid.
            if(!atCenter&&!outside&&!MatchesWheelMouse(grab,at))return;
            if(!atCenter&&!outside&&at==wheelAnchorR7)return;
            warpedR8=false;
            waitForMotionR8=false;
        }
        wheelCursorR7=at;
        var f=wheelFrameR7;
        roadSlot=f.Root;skySlot=f.Sky;detailSlot=-1;
        // A dwell, its repeated move or a release at the old position
        // cannot pick the item underneath it on a new page. A real move
        // through the hub arms even a second stroke in the same direction.
        if(waitForMotionR8){
            var drift=at-wheelAnchorR7;
            if(!atCenter&&!outside&&drift.X*drift.X+drift.Y*drift.Y<36)return;
            waitForMotionR8=false;
        }
        int key=WheelPaint.PickR7(f.Page,f.Center,at,grab.Radius);
        if(key!=hotR7){
            hotR7=key;
            waitingR7=release?null:WheelPaint.NextR7(f.Page,key);
            if(waitingR7!=null){
                hoverStampR7=stamp;
                hoverSinceR7=Stopwatch.GetTimestamp();
                wheelTimerR7.Start();
            }else wheelTimerR7.Stop();
        }
        if(f.Page==WheelPageR7.Main)roadSlot=key;
        else if(f.Page==WheelPageR7.Air)skySlot=key;
        else detailSlot=key==WheelPaint.HoldToolR7?-1:key;
    }
    void ReleaseWheelR7(Point at){
        // More is navigation only. Any real pen, including a parent with
        // presets, can be picked before the next page opens.
        var choice=hotR7>=0&&hotR7!=WheelPaint.MoreR7?RoadSlotId:null;
        int detail=detailSlot;
        DropRoadGrab();
        if(choice==null)return;
        ApplySector(choice,detail);
        HoverBrush(at);
    }
    void PaintBranches(DrawingContext dc,RoadGrab grab){
        var f=wheelFrameR7;
        int active=f.Page switch{
            WheelPageR7.Main=>IsSky(roadTool)?2:roadTool=="dm"?5:Array.IndexOf(fullWheel,roadTool),
            WheelPageR7.Tap=>lastDamage81?WheelPaint.DamageR8:WheelPaint.NormalTap81,
            WheelPageR7.Air=>lastSky81,
            WheelPageR7.Ground=>groundCurve,WheelPageR7.Up or WheelPageR7.Down=>-1,
            _=>f.Sky==4?crushCurve:airCurve
        };
        string pen=f.Sky<0?"":skyBrushes[f.Sky];
        double progress=waitingR7==null?0:Math.Clamp((HoverElapsedR7)/(double)OpenDelayR7,0,1);
        WheelPaint.LabelsR7(dc,f.Page,f.Center,grab.Radius,hotR7,active,
            road.ShowLines,exEnabled,airCurve,groundCurve,crushCurve,crushPlane109,
            HasEndR7(pen,false),HasEndR7(pen,true),progress,Brush81);
    }
    void ApplySector(string id,int detail){
        var before=Brush81;
        if(id=="tap"&&detail==WheelPaint.DamageR8)id="dm";
        if(detail is WheelPaint.NodeStartR7 or WheelPaint.NodeEndR7){
            int mask=NodeMaskR7(id,detail==WheelPaint.NodeEndR7);
            if(mask==0)return;
            nodeFlagsR7^=mask;
        }else if(detail==WheelPaint.ModeR7&&id=="crush")crushPlane109=!crushPlane109;
        else if(detail>=0){
            if(id is "line" or "slide" or "crush")RememberCurveR7(id,detail,fromWheel:true);
        }
        // Only a committed wheel choice updates recall. Hover, cancellation,
        // switching to Select and toggling the grid must leave it intact.
        if(IsSky(id))lastSky81=Array.IndexOf(skyBrushes,id);
        if(id is "tap" or "dm")lastDamage81=id=="dm";
        if(id==roadTool&&id is "line" or "slide" or "crush"){
            if(id=="crush"&&!crushPlane109&&sliceTick!=null)ClearSlice();
            ClearBrushHover();
            if(id is "line" or "crush")road.Air=true;
            RefreshRoad();
        }else ActivateRoadTool(id,detail);
        if(before!=Brush81)SaveBrushR7();
    }
}
