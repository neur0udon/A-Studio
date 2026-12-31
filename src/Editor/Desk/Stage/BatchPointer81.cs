using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow {
    BatchItems81? batchDrag81;
    (double Time,double Height,long Snap) batchOrigin81;

    void ArmBatch81(bool copy){
        if(RoadCaptured||Rolling||roadTool!="select"||trail!=null||sliceTick!=null)return;
        FlushCoord110();
        if(invalidCoord110&&coords110!=null)throw new InvalidOperationException("请先检查音符参数。");
        batchArmed81=null;
        var group=GatherBatch81(copy);
        CloseCoord110();CloseArrowMenu();ResetPile();
        batchArmed81=group;
        RefreshRoadTools();road.InvalidateVisual();
    }

    bool PressBatch81(PointerPressedEventArgs e,SightPlane plane,Point at){
        if(batchArmed81 is not {} group)return false;
        if(e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Control)){batchArmed81=null;return false;}
        if(!FloorSnapR2(plane,road.Data!,at,false,out _)){
            RoadReport("请在地面网格按住左键预览，Esc 取消。",true);return true;
        }
        batchArmed81=null;
        moved110=false;
        roadGrab=new(e.Pointer,MouseButton.Left,e.Timestamp,group.Frame,plane,at,default,0,
            false,"place-batch81",null,RenderScaling);
        batchDrag81=group;
        e.Pointer.Capture(road);
        if(e.Pointer.Captured!=road)DropRoadGrab();
        else UpdateBatch81(roadGrab,at,false);
        return true;
    }

    bool SelectedAnchor81(InkPath path,Grip? grip,Point at,SightPlane plane){
        if(grip?.ActionTick is long time&&road.ActionsR7.Contains((path.Id,time)))return true;
        if(!road.Marked.Contains(path.Id))return false;
        if(road.Parts.First(path.Id)<0)return true;
        int node=grip?.Node??-1;
        return node>=0?road.Parts.Touches(path.Id,node):
            road.Parts.Has(path.Id,Segment110(path,-1,at,plane));
    }

    bool BatchAnchor81(RoadGrab grab){
        var pick=PickRoadFiltered(grab.Plane,grab.Start,false,false,true);
        if(pick.Hit is {} hit){
            var node=hit.Node;
            batchOrigin81=(node.Tick,node.Elevated?node.Height:0,(long)node.Tick);
            return true;
        }
        var grip=pick.Grip;
        var v=grip?.Shape??pick.Body;
        if(v==null)return false;
        if(grip?.ActionTick is long t){
            batchOrigin81=(t,SkyLevel108(v,t),t);
            return true;
        }
        int nodeIndex=grip?.Node??-1;
        var pivot=v.Nodes[nodeIndex>=0?nodeIndex:Segment110(v,-1,grab.Start,grab.Plane)];
        double height=v.Sky?pivot.HeightZ:0;
        double time=pivot.Tick;
        if(nodeIndex<0){
            if(v.Sky&&ContactR5(v,grab.Plane,grab.Start,false,out var anchor,out _,out var z)){
                height=z;time=anchor;
            }else time=PerspectiveGeometry.AtY(grab.Plane,grab.Start.Y,height);
        }
        batchOrigin81=(time,height,pivot.Tick);
        return true;
    }

    void StartBatchDrag81(RoadGrab grab,Point at,bool release){
        if(!road.BatchR7){if(release)DropRoadGrab();return;}
        if(!BatchAnchor81(grab)){
            // A blank start can replace a rectangle without first clearing it.
            // Dragging an unrelated note must not move the old selection.
            if(!Rolling&&PickRoad(grab.Plane,grab.Start,false) is {Grip:null,Hit:null,Body:null}){
                roadGrab=grab with{Tool="box"};
                UpdateRoadPointer(roadGrab,at,release);
            }else{
                DropRoadGrab();
                RoadReport("请从已选的键或线身开始拖动。");
            }
            return;
        }
        batchDrag81=GatherBatch81(false);
        roadGrab=grab with{Tool="move-batch81"};
        dragSerialR2=book.Serial;lastYDragR2=at.Y;samplePlaneR2=grab.Plane;
        UpdateBatch81(roadGrab,at,release);
    }

    void UpdateBatch81(RoadGrab grab,Point at,bool release){
        var group=batchDrag81??throw new InvalidOperationException("选区已取消。");
        bool place=grab.Tool=="place-batch81";
        long dt;
        int dx=0;
        if(place){
            if(!FloorSnapR2(grab.Plane,road.Data!,at,false,out var point)){
                batchGhost81=null;
                if(release)DropRoadGrab();
                road.InvalidateVisual();RoadReport("落点须在地面网格内。",true);return;
            }
            dt=point.Tick-group.First;
        }else{
            var (time,height,snap)=batchOrigin81;
            (dx,dt)=DragDelta(grab,at,time,height,snap);
            dt=Math.Clamp(dt,-group.First,DeskMotion.Limit-group.Last);
            dx=(int)CutR5.ClampShift(dx,group.Low,group.High,false);
        }
        try{
            if(batchGhost81==null||batchGhost81.Dt!=dt||batchGhost81.Dx!=dx)
                batchGhost81=PlanBatch81(group,dt,dx);
        }catch(InvalidOperationException ex){
            batchGhost81=null;
            if(release)DropRoadGrab();
            road.InvalidateVisual();RoadReport(ex.Message,true);return;
        }
        if(release){
            var plan=batchGhost81;
            DropRoadGrab();
            PublishBatch81(plan);
        }else{
            RoadReport($"{(group.Copy?"复制":place?"剪切":"移动")} · {group.First+dt} t · 松开落下 · Esc 取消");
            road.InvalidateVisual();
        }
    }

    void PaintBatch81(DrawingContext dc,SightPlane p,BatchGhost81 preview){
        int count=0,elevated=0,paths=0,selected=0;
        long tick=preview.Source.First+preview.Dt;
        if(tick>=p.Start&&tick<=p.Far)
            dc.DrawLine(RoadGood,p.Project(tick,0),p.Project(tick,16));
        using var alpha=dc.PushOpacity(.58);
        road.DrawBatchGround(dc,p,preview.Moved);
        foreach(var row in preview.Source.Rows){
            var n=row.Key;
            long t=n.Tick+preview.Dt;
            if(t<p.Start||t>p.Far)continue;
            double x=row.Left+preview.Dx;
            if(n.Kind==Variant.AirUC){
                if(AirDiagonal.Build(p,t,x,n.Width,8,row.Style.Lean+1,true,out var arrow))
                    (arrow with{Inverted=row.Style.Inverted}).Paint(dc,true,road.ArrowPreviewTime(p));
                continue;
            }
            var left=p.Project(t,x);
            var right=p.Project(t,x+n.Width);
            double h=p.GroundHeight(p.Scale(t));
            var rect=new Rect(left.X,left.Y-h*.5,Math.Max(1,right.X-left.X),h);
            using var cap91=dc.PushTransform(p.FaceTransform91(p.Scale(t),ref rect));
            NoteSkin.Draw(dc,n.Kind,n.Width,rect);
            dc.DrawRectangle(null,RoadGood,rect,2,2);
        }
        foreach(var v in preview.Moved)if(v.Sky)
            road.DrawInk(dc,p,v,true,ref count,ref elevated,ref paths,ref selected);
        foreach(var hits in preview.Hits)foreach(long t in hits.Times)
            if(t>=p.Start&&t<=p.Far)PreviewSurface.PaintAction(dc,p,hits.Owner,t,true);
    }
}
