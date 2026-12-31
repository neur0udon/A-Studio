using Avalonia;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // Keep the original footprint separately. An Air Slide stores only an
    // axis, so a width of three must survive the two placement gestures.
    sealed record MountR8(RevisionKey Key,int Serial,string Tool,PenNode Anchor,Guid? Stroke=null);
    MountR8? pendingMountR8;
    bool CanMountR8=>road.Data!=null&&!Rolling&&trail==null&&sliceEdit==null&&
        roadTool!="crush"&&CanJoin109;

    static bool MountTargetR8(PerspectiveData data,RoadHit hit,bool allowAir)=>hit.Direct&&
        (hit.Node.Kind switch {
            M11.Kind.Tap or M11.Kind.ExTap or M11.Kind.Damage or M11.Kind.Flick=>true,
            M11.Kind.Hold or M11.Kind.Slide=>AirHeads110.GroundTail(hit.Node),
            M11.Kind.Air=>allowAir&&(uint)hit.Index<(uint)data.Frame.Items.Length&&
                data.Frame.Items[hit.Index].Reference!=null,
            _=>false
        });

    // Only an unambiguous project Down can be turned into an Up. Never
    // overwrite an imported row, an occupied start, or a stack of arrows.
    bool OccupiedMountR8(PenNode anchor,out InkPath? down){
        down=null;
        var data=road.Data!;
        if(data.AirStarts109.Contains((anchor.Tick,anchor.LaneX,anchor.Width)))return true;
        if(data.Chart is {} chart){
            for(int k=chart.First(anchor.Tick);k<data.ByTime.Length;k++){
                int index=data.ByTime[k];
                var n=chart.Physical[index];
                if(n.Tick!=anchor.Tick)break;
                if(n.Kind==M11.Kind.Air&&n.Role!="CC"&&n.Width==anchor.Width&&
                   data.LaneXR6(index)==anchor.LaneX)return true;
            }
        }
        foreach(var path in book.Current){
            if(path.First>anchor.Tick)break;
            if(path.First!=anchor.Tick||!ArrowGlyph.Valid(path.Pen))continue;
            var point=path.Nodes[0];
            if(point.LaneX!=anchor.LaneX||point.Width!=anchor.Width)continue;
            if(down!=null||ArrowGlyph.Rise(path.Pen)){down=null;return true;}
            down=path;
        }
        return down!=null;
    }

    bool PreviewMountR8(SightPlane plane,Point at,out PenNode anchor){
        if(!Source109(plane,at,out anchor,out var frame,automatic:true))return false;
        ClearBrushHover(remember:true);
        pathHover=at;
        ShowSource109(anchor,frame);
        if(StagedAirR3(roadTool)){
            // Hover highlights the beat. The upright grid still requires a click.
            proposal=null;beatHint=anchor.Tick;
        }else if(OccupiedMountR8(anchor,out _)){
            proposal=null;pathBlock="这里已有 Air 箭头。";
        }
        road.InvalidateVisual();
        return true;
    }

    void MountGestureR8(RoadGrab grab,bool release){
        if(!CanMountR8||!PreviewMountR8(grab.Plane,grab.Start,out var anchor)){DropRoadGrab();return;}
        if(!release)return;
        var next=proposal;var point=tip;var reason=pathBlock;
        DropRoadGrab();
        if(reason!=null){RoadReport(reason,true);return;}
        if(StagedAirR3(roadTool)&&point is {} seed){
            LockBeatR3(roadTool,seed,joined:true);
            if(joinedR6==seed)pendingMountR8=new(grab.Key,book.Serial,roadTool,anchor);
        }else if(next!=null){
            var arrow=next with{Id=Guid.NewGuid()};
            PathSave("edit",[arrow],[]);
            SelectPath(arrow);
        }
    }

    // Bind the confirmed first point to this draft only. Moving the point
    // away from its source deliberately returns to free placement.
    void BindMountR8(InkPath next){
        if(pendingMountR8 is not {} mount)return;
        var origin=mount.Anchor;
        var first=next.Nodes[0];
        if(road.Data?.Frame.Key!=mount.Key||book.Serial!=mount.Serial||next.Pen!=mount.Tool||
           first.Tick!=origin.Tick||AirHeads110.KeyX(first.AxisX)!=AirHeads110.KeyX(origin.AxisX)||
           next.Pen=="airhold"&&first.Width!=origin.Width||
           (mount.Stroke is {} id?id!=next.Id:joinedR6==null||trail!=null||book.Contains(next.Id))){
            pendingMountR8=null;return;
        }
        pendingMountR8=mount with{Stroke=next.Id};
    }

    InkPath[] MountedStrokeR8(InkPath next){
        if(pendingMountR8 is not {} mount||mount.Stroke!=next.Id)return [next];
        if(!OccupiedMountR8(mount.Anchor,out var down))
            return [next,new InkPath(Guid.NewGuid(),"arrow-UC",false,[mount.Anchor])];
        return down==null?[next]:[next,down with{Pen=ArrowGlyph.Code(true,ArrowGlyph.Side(down.Pen))}];
    }
}
