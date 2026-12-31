using Avalonia;

namespace AStudio;
internal sealed partial class DesktopWindow {
    // A width of 16 always fits at 0. The placement preview and commit share this rule.
    int FitStart(int lane)=>Math.Clamp(lane,0,16-roadWidth);

    // Preserve the pointer offset in lane units, even if the pitch changes at the new depth.
    // A horizontal-only gesture must also preserve a previously unsnapped tick.
    (int X,long T) DragDelta(RoadGrab grab,Point at,double tick,double height,long reference)
        =>DragDelta(grab,at,tick,height,reference,out _);
    (int X,long T) DragDelta(RoadGrab grab,Point at,double tick,double height,long reference,out double exact){
        exact=0;
        var p=grab.Plane;
        var d=at-grab.Start;
        double raw=tick;
        long dt=0;
        if(Math.Abs(d.Y)>=2||lengthScrolled&&samplePlaneR2?.Start!=p.Start){
            raw=PerspectiveGeometry.AtY(samplePlaneR2??p,p.Project(tick,8,height).Y+d.Y,height);
            double t=Math.Clamp(reference+(raw-tick),0,DeskMotion.Limit);
            dt=road.Data!.Grid.Snap(t,session.Divisions)-reference;
        }
        // At different depths a whole lane can fit inside the screen-space
        // dead zone. Edge drags are quantized after inverse projection.
        bool edge=grab.Hit is {Edge:not 0}||pathGrip is {Edge:not 0};
        if(Math.Abs(d.X)<2&&(!edge||Math.Abs(d.Y)<2))return(0,dt);
        double center=p.Width*.5;
        double dx=((at.X-center)/(samplePlaneR2??p).Scale(raw)-(grab.Start.X-center)/p.Scale(tick))*16/p.Across;
        exact=dx;
        return ((int)Math.Round(Math.Clamp(dx,-32,32),MidpointRounding.AwayFromZero),dt);
    }
    static (int X,int Width) FitEdge(int x,int width,int edge,int dx){
        int right=x+width;
        if(edge<0)x=Math.Clamp(x+dx,0,right-1);
        else right=Math.Clamp(right+dx,x+1,16);
        return (x,right-x);
    }
    // The opposite edge is fixed when resizing. Restrict the displacement
    // to whole steps that fit, even when the starting edges lie between lanes.
    PenNode DragLaneR6(PenNode n,int edge,int dx){
        double left=n.LaneX;
        int min=edge>0?1-n.Width:Math.Min(0,(int)Math.Ceiling(road.GridLeft108-left));
        int max=edge<0?n.Width-1:Math.Max(0,(int)Math.Floor(road.GridRight108-left-n.Width));
        if(edge<0)min=Math.Max(min,n.Width-16);
        if(edge>0)max=Math.Min(max,16-n.Width);
        dx=Math.Clamp(dx,min,max);
        return dx==0?n:n.WithLaneR6(edge>0?left:left+dx,n.Width+edge*dx);
    }
    // Reject only this position. Keep capture until mouse-up so dragging
    // back to a supported centre can still finish the same gesture.
    bool BlockDrag813(string? issue,bool release){
        if(issue==null){
            if(pathBlock!=null&&stageReadout.Text==pathBlock&&!checkpoint.StorageFault)RoadReport("");
            pathBlock=null;
            return false;
        }
        proposal=null;movingR5=null;tip=null;actionTip=null;cachedBar110=null;
        if(widthDraft81!=null){widthDraft81=null;SyncNumbers();}
        if(release)DropRoadGrab();
        else{pathBlock=issue;road.InvalidateVisual();}
        if(!checkpoint.StorageFault)RoadReport(issue,true);
        return true;
    }
    void PathDrag(RoadGrab grab,Point at,bool release){
        var grip=pathGrip!;
        var v=grip.Shape;
        var nodes=v.Nodes;
        double z=v.Sky?8:0;
        double? bodyTime=null;
        if(CornerR5.Spatial(v.Pen)){
            if(grip.ActionTick is long action)z=SkyLevel108(v,action);
            else if(grip.Node>=0)z=nodes[grip.Node].HeightZ;
            else if(ContactR5(v,grab.Plane,grab.Start,false,out var hit,out _,out var height)){
                bodyTime=hit;z=height;
            }
        }
        if(AirDiagonal.Project(grab.Plane,v.Pen,nodes[0],out var glyph)&&
           !(glyph.CenterBand is {} centerBand&&centerBand.Contains(grab.Start))){
            double ground=grab.Plane.Project(v.First,8).Y;
            double rise=ground-grab.Plane.Project(v.First,8,8).Y;
            if(rise>0)z=Math.Clamp((ground-grab.Start.Y)*8/rise,0,20);
        }
        InkPath? changed=null;
        long? focus=grip.ActionTick;
        if(focus is long act&&grab.Tool=="path-grip"){DragAction(grab,at,release,v,act);return;}
        if(grab.Tool=="path-move"){
            double anchor=bodyTime??focus??(grip.Node<0?PerspectiveGeometry.AtY(grab.Plane,grab.Start.Y,z):nodes[grip.Node].Tick);
            if(grip.Node<0&&focus==null&&road.Parts.Count>0&&(nodes.Length>2||road.Parts.Count>1)){
                MovePartsR5(grab,at,release,v,anchor,z);
                return;
            }
            // A segment can be grabbed anywhere, including between beats.
            var (dx,dt)=DragDelta(grab,at,anchor,z,focus??(grip.Node<0?v.First:nodes[grip.Node].Tick),out double exact);
            bool custom=v.Pen=="line"||v.Pen=="crush"&&(road.XAxis108!=null||nodes.Any(n=>n.CenterX!=null));
            var (lo,hi)=CutR5.Limits(v,custom,road.XAxis108?.Min??0,road.XAxis108?.Max??16);
            double delta=dx;
            if(custom&&exact!=0&&road.XAxis108 is {} stops){
                double pin=nodes[Math.Max(grip.Node,0)].AxisX;
                delta=(stops.SnapCentre(pin+exact,nodes[Math.Max(grip.Node,0)].Width)??pin)-pin;
                if(delta*exact<=0)delta=0;
            }
            delta=CutR5.ClampShift(delta,lo,hi,custom);
            dt=Math.Clamp(dt,-v.First,DeskMotion.Limit-v.Last);
            if(delta!=0||dt!=0)changed=CutR5.Shift(v,delta,dt,custom);
            focus+=dt;
        }else{
            int i=grip.Node;
            var n=nodes[i];
            var (dx,dt)=DragDelta(grab,at,n.Tick,z,n.Tick,out double exact);
            int gap=CornerR5.Spatial(v.Pen)?0:1;
            long low=i==0?0:nodes[i-1].Tick+gap;
            long high=i==nodes.Length-1?DeskMotion.Limit:nodes[i+1].Tick-gap;
            KeepActions(v,i,ref low,ref high);
            long time=n.Tick+dt;
            // Stop at the nearest *legal grid point*, not an arbitrary neighbour + 1.
            if(time<low||time>high){
                long good=n.Tick,bad=time;
                while(Math.Abs(bad-good)>1){
                    long mid=good+(bad-good)/2;
                    long snapped=road.Data!.Grid.Snap(mid,session.Divisions);
                    if(snapped>=low&&snapped<=high)good=mid;
                    else bad=mid;
                }
                time=road.Data!.Grid.Snap(good,session.Divisions);
                if(time<low||time>high)time=n.Tick;
            }
            if(grip.Edge==0&&v.Pen is "hold" or "airhold")dx=0;
            PenNode next;
            if(grip.Edge!=0&&v.Pen is "airhold" or "crush"){
                bool free=road.XAxis108!=null||n.CenterX!=null;
                int width=n.RailDragWidth81(grip.Edge*dx,free);
                next=n.ResizeRail81(width,free) with{Tick=time};
            }else if(v.Pen=="line"||v.Pen=="crush"&&(road.XAxis108!=null||n.CenterX!=null)){
                var axis=road.XAxis108;
                var bounds=SkyAxis108.Centres(road.GridLeft108,road.GridRight108,n.Width);
                double lo=Math.Min(n.AxisX,bounds.Low),hi=Math.Max(n.AxisX,bounds.High);
                double c=n.AxisX;
                if(grip.Edge==0&&exact!=0){
                    double nextX=axis?.SnapCentre(c+exact,n.Width)??c+dx;
                    if((nextX-c)*exact>0)c=Math.Clamp(nextX,lo,hi);
                }
                next=(c==n.AxisX?n:n.AtCenter(c,v.Pen=="line"?0:n.Width)) with{Tick=time};
            }else next=DragLaneR6(n,grip.Edge,dx) with{Tick=time};
            if(next!=n){
                var copy=nodes.ToArray();
                copy[i]=next;
                if(v.Pen is "hold" or "airhold")
                    copy[1-i]=copy[1-i] with{X=next.X,CenterX=next.CenterX,Width=next.Width};
                changed=v with{Nodes=copy,Actions=CornerR5.LastAt(nodes,i)?MoveAction(v.Actions,n.Tick,time):v.Actions};
                changed.Validate();
            }
        }
        if(BlockDrag813(changed==null?null:road.Grid91.Change(v,changed)??Center813.PathChange(v,changed),release))return;
        proposal=changed;
        tip=null;
        road.InvalidateVisual();
        if(!release)return;
        DropRoadGrab();
        if(changed==null)return;
        var prior=InspectingR5?coords110:null;
        PathSave("edit",[changed],[]);
        changed=book.Saved813(changed);
        if(focus is long tick)SelectAction(changed,tick);
        else SelectPath(changed);
        if(prior?.Path?.Id==changed.Id){
            if(focus is long time)OpenAction110(changed,time,Math.Max(0,CornerR5.End(changed.Nodes,time)-1),at.X);
            else OpenSegment110(changed,prior.Start,at.X,prior.Pin);
        }
    }
}
