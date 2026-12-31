using Avalonia;
using Avalonia.Media;
using Avalonia.Input;
namespace AStudio;

internal sealed partial class DesktopWindow {
    // Ctrl placement copies only the musical position of the object below.
    // The new item remains an independent project edit, never a native write.
    bool CanJoin109=>CanEditRoad&&road.Air&&book.Error==null&&sliceTick==null&&
        roadTool is "air" or "down" or "line" or "airhold" or "crush";
    Rect? linkSource109;
    bool Source109(SightPlane plane,Point at,out PenNode node,out Rect frame,bool automatic=false){
        node=default;frame=default;
        bool allowAir=roadTool is "airhold" or "line" or "crush";
        bool found=false,chosen=false;
        double nearest=double.PositiveInfinity;
        void Offer(PenNode item,Rect box,bool selected,double d,ref PenNode output,ref Rect bounds){
            if(found&&(selected==chosen?d>=nearest:chosen))return;
            if(item.Width<1||item.Width>16||road.Grid91.X(item.AxisX,item.Width)!=null)return;
            nearest=d;found=true;chosen=selected;
            output=new PenNode(item.Tick,item.X,item.Width){CenterX=item.CenterX};
            bounds=box;
        }
        // Project-owned Hold/Slide caps and arrows. The thin ribbon itself
        // is not a note and must never turn a near miss into an attachment.
        foreach(var v in book.Current){
            if(v.First>plane.Far)break;
            if(v.Last<plane.Start||v.Pen is not ("tap" or "hold" or "slide")&&!(allowAir&&ArrowGlyph.Valid(v.Pen)))continue;
            int last=v.Nodes.Length-1;
            int lo=automatic?(v.ExAnchor814?0:last):SkyChange109.LowerBound(v.Nodes,(long)Math.Ceiling(plane.Start));
            // Inspect at most two real endpoints, even on a many-segment Slide.
            int step=automatic?Math.Max(1,last):1;
            for(int i=lo;i<v.Nodes.Length&&v.Nodes[i].Tick<=plane.Far;i+=step){
                var n=v.Nodes[i];
                if(n.Tick<plane.Start||automatic&&!AirHeads110.GroundAnchor(v,i))continue;
                var slot=PreviewSurface.InkBox(plane,v.Pen,n);
                double diff=Math.Abs(slot.Center.Y-at.Y);
                if(AirDiagonal.Project(plane,v.Pen,n,out var diagonal)){
                    if(!diagonal.Hit(at,out _,out diff))continue;
                }else if(at.X<slot.X||at.X>=slot.Right||diff>(automatic?slot.Height*.5:Math.Max(4.5,slot.Height*.5)))continue;
                Offer(n,slot,road.Marked.Contains(v.Id),diff,ref node,ref frame);
            }
        }
        var data=road.Data!;
        foreach(var hit in PerspectiveGeometry.Hits(data,plane,at,allowAir)){
            var n=hit.Node;
            if(automatic&&!MountTargetR8(data,hit,allowAir))continue;
            if(n.Elevated&&(!allowAir||n.Kind!=M11.Kind.Air)||n.Role=="CC"||
                n.Width!=(int)n.Width||n.Width is <1 or >16||n.Tick!=(long)n.Tick)continue;
            double left=data.LaneXR6(hit.Index);
            if(!double.IsFinite(left)||road.Grid91.X(left+n.Width*.5,(int)n.Width)!=null)continue;
            var item=new PenNode((long)n.Tick,0,(int)n.Width).WithLaneR6(left,(int)n.Width);
            var slot=new Rect(hit.Bounds.Left,hit.Bounds.Top,hit.Bounds.Width,hit.Bounds.Bottom-hit.Bounds.Top);
            Offer(item,slot,data.Selected.Contains(hit.Index),Math.Abs(slot.Center.Y-at.Y),ref node,ref frame);
        }
        return found;
    }
    void PreviewJoin109(SightPlane plane,Point at){
        ClearPathGhost();pathHover=at;
        if(!CanJoin109||!Source109(plane,at,out var n,out var frame))return;
        ShowSource109(n,frame);
    }
    void ShowSource109(PenNode n,Rect frame){
        linkSource109=frame;
        bool arrow=roadTool is "air" or "down";
        string pen=arrow?ArrowCode(roadTool):roadTool;
        if(pen=="line")n=PenNode.Line(n.Tick,n.AxisX);
        if(!arrow&&trail is {} start){
            if(start.Pen!=pen||!CornerR5.Follows(pen,start.Last,n.Tick)){
                pathBlock=CornerR5.OrderHint(pen);return;
            }
            if(pen=="airhold")n=start.Nodes[0] with{Tick=n.Tick};
            proposal=start with{Nodes=[..start.Nodes,n with{Curve=CurveFor(pen)}]};
        }else proposal=new InkPath(Guid.Empty,pen,false,[n]);
        tip=n;
        road.PlacementInfo=pen=="line"?$"{BrushX813(n.AxisX)}  ·  {n.Tick} t":$"{BrushX813(n.AxisX)}  ·  宽 {n.Width}  ·  {n.Tick} t";
    }
    void JoinGesture109(RoadGrab grab,Point at,bool release){
        PreviewJoin109(grab.Plane,at);
        road.InvalidateVisual();
        if(!release)return;
        var next=proposal;var why=pathBlock;
        DropRoadGrab();
        if(next==null){RoadReport(why??"请对准地面音符或长条端点。",true);return;}
        if(!StagedAirR3(next.Pen)&&road.Grid91.Change(trail,next) is {} issue){RoadReport(issue,true);return;}
        if(StagedAirR3(next.Pen)){LockBeatR3(next.Pen,next.Nodes[^1],joined:true);return;}
        if(next.Id==Guid.Empty)next=next with{Id=Guid.NewGuid()};
        if(ArrowGlyph.Valid(next.Pen)){
            next=next with{IndependentR8=true};
            PathSave("edit",[next],[]);
            SelectPath(next);
        }else CommitStroke109(next);
    }
    void AttachFromArrow109(InkPath arrow,string pen){
        var start=arrow.Nodes[0];
        ChangeRoadTool(pen);
        StagedSelection([]);
        trail=BeginPath(pen,pen=="line"?PenNode.Line(start.Tick,start.AxisX):start);
        road.Data!.DraftEnd=Math.Min(DeskMotion.Limit,trail.Last+3840d);
        RefreshRoad();
    }
    void ApplyArrow109(InkPath source,int id){
        if(id<3){TurnArrow(source,id);return;}
        if(id==3){
            var current=source;
            var changed=current with{Pen=ArrowGlyph.Code(!ArrowGlyph.Rise(current.Pen),ArrowGlyph.Side(current.Pen))};
            PathSave("edit",[changed],[]);SelectPath(changed);
        }else if(id is 4 or 5)AttachFromArrow109(source,id==4?"airhold":"line");
    }
}
