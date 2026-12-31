using Avalonia;

namespace AStudio;

internal sealed partial class DesktopWindow {
    long? actionTip;
    bool PendingHead=>trail is {Nodes.Length:1,Pen:not "crush"};

    void PreviewAction(SightPlane plane,Point at){
        ClearPathGhost();pathHover=at;
        if(!road.Air){pathBlock="请先显示 Air 层。";return;}
        if(ActionOwnerR3() is not {} owner){cachedBar110=null;pathBlock=SelectForActionR3;return;}
        GroundActionR2(plane,at,owner);
    }

    void ActionGesture(RoadGrab grab,Point at,bool release){
        if(widthDraft81==null&&widthOrigin81 is {} origin&&
            FloorSnapR2(grab.Plane,road.Data!,at,false,out var beat)&&beat.Tick!=origin.Tick)freeDraw81=true;
        bool resize=widthOrigin81!=null&&HorizontalWidth81(at-grab.Start);
        PreviewAction(grab.Plane,resize?grab.Start:at);
        if(proposal is {Pen:"line"} preview&&actionTip is long atTick){
            if(grab.Start==at&&widthOrigin81==null)widthOrigin81=preview.ActionPoint(atTick);
            if(resize){
                int w=SizeAt81(grab,at,preview,atTick,1);
                widthDraft81=preview.ActionPoint(atTick) with{Width=w};
                SyncNumbers();
                proposal=preview.WithHits81(SkyChange109.Hits(preview).Append(atTick).Order().ToArray(),null,atTick,w);
            }
        }
        road.InvalidateVisual();
        if(!release)return;
        if(ActionOwnerR3()==null){
            DropRoadGrab();
            ChooseForActionR3(grab.Plane,grab.Start);
            return;
        }
        var shape=resize?ActionOwnerR3():proposal;string? error=pathBlock;
        int? width=widthDraft81?.Width;
        var tick=actionTip;
        DropRoadGrab();
        if(error!=null||shape==null||tick==null||!IsActionOwnerR3(shape)){RoadReport(error??"Action 未落笔。",true);return;}
        long[] actions=SkyChange109.Hits(shape);
        int pos=~Array.BinarySearch(actions,tick.Value);
        long[] next=new long[actions.Length+1];
        Array.Copy(actions,next,pos);
        next[pos]=tick.Value;
        Array.Copy(actions,pos,next,pos+1,actions.Length-pos);
        var previous91=shape;
        shape=shape.WithHits81(next,null,tick,width);
        if(road.Grid91.Change(previous91,shape) is {} invalid91){RoadReport(invalid91,true);return;}
        if(Center813.Review(shape.ActionPoint(tick.Value),true) is {} issue){RoadReport("Action · "+issue,true);return;}
        PathSave("edit",[shape],[]);
        SelectAction(shape,tick.Value);
    }
    void SelectAction(InkPath owner,long tick,bool detail=false){
        SelectPath(owner);
        road.MarkedAction=(owner.Id,tick);
        road.InvalidateVisual();
        if(detail)RoadReport($"Action  ·  {tick} t  ·  {PenName(owner.Pen)}");
    }
    bool DeleteAction(){
        if(road.MarkedAction is not {} key||road.Marked.Count!=1||!road.Marked.Contains(key.Id))return false;
        var owner=book.Current.Single(p=>p.Id==key.Id);
        var actions=owner.Actions;
        // Never escalate a stale point selection to an entire line deletion.
        if(actions==null||Array.BinarySearch(actions,key.Tick)<0){
            StagedSelection([]);RoadReport("请重新选择 Action。",true);return true;
        }
        PathSave("edit",[owner.WithHits81(actions.Where(t=>t!=key.Tick).ToArray())],[]);
        return true;
    }
    void SelectHandle(Grip grip,bool detail=false){
        if(grip.ActionTick is long time)SelectAction(grip.Shape,time,detail);
        else SelectPath(grip.Shape,detail);
    }
    void FindAction(SightPlane p,Point at,InkPath path,ref Grip? best,ref double distance){
        if(path.Actions is not {Length:>0} actions)return;
        int index=Array.BinarySearch(actions,(long)Math.Ceiling(p.Start));
        if(index<0)index=~index;
        for(;index<actions.Length&&actions[index]<=p.Far;index++){
            long time=actions[index];
            var slot=PreviewSurface.ActionBox(p,path,time);
            var margin=Math.Max(0,(9-slot.Height)*.5);
            if(at.X<slot.Left||at.X>=slot.Right||at.Y<slot.Top-margin||at.Y>slot.Bottom+margin)continue;
            double dt=Math.Abs(at.Y-slot.Center.Y);
            if(best!=null){
                if(dt>distance)continue;
                if(best.Edge!=0&&best.Node>=0&&path.Nodes[best.Node].Tick==time)continue;
            }
            double band=Math.Min(7,slot.Width*.225);
            int edge=at.X-slot.Left<=band?-1:slot.Right-at.X<=band?1:0;
            best=new(path,-1,edge,time);distance=dt;
        }
    }

    // Between endpoints, actions retain their timing as a curve changes.
    // Moving an endpoint with an attached action takes the action with it.
    static void KeepActions(InkPath path,int node,ref long low,ref long high){
        if(path.Actions is not {Length:>0} actions)return;
        long tick=path.Nodes[node].Tick;
        int k=Array.BinarySearch(actions,tick);
        if(k>=0&&CornerR5.LastAt(path.Nodes,node)){
            if(node>0)low=Math.Max(low,path.First+1);
            if(k>0)low=Math.Max(low,actions[k-1]+1);
            if(k+1<actions.Length)high=Math.Min(high,actions[k+1]-1);
        }else{
            if(node==0)high=Math.Min(high,actions[0]-1);
            if(node==path.Nodes.Length-1)low=Math.Max(low,actions[^1]);
        }
    }
    static long[]? MoveAction(long[]? actions,long from,long to){
        if(actions==null||from==to)return actions;
        int index=Array.BinarySearch(actions,from);
        if(index<0)return actions;
        var copy=actions.ToArray();copy[index]=to;Array.Sort(copy);
        return copy;
    }
    void DragAction(RoadGrab grab,Point at,bool release,InkPath v,long tick){
        long newTick;
        int edge=pathGrip?.Edge??0;
        if(edge!=0)newTick=tick;
        else if(VaryingPlane108(v)){
            var slot=PreviewSurface.ActionBox(grab.Plane,v,tick);
            var movement=at-grab.Start;
            // Retain the finger-to-cap offset on the first move. On a
            // sloping line the target tick belongs to its own height.
            var target=new Point(slot.Center.X+movement.X,slot.Bottom+movement.Y);
            newTick=movement.X*movement.X+movement.Y*movement.Y<4?tick:SkySnap108(v,grab.Plane,target);
            if(newTick<0)newTick=SkySnap108(v,grab.Plane,at);
        }else{
            var (_,dt)=DragDelta(grab,at,tick,8,tick);
            newTick=tick+dt;
        }
        bool changed=tick!=newTick;
        bool valid=newTick>v.First&&newTick<=v.Last&&(!changed||Array.BinarySearch(v.Actions!,newTick)<0);
        proposal=changed&&valid?v.WithHits81(MoveAction(v.Actions,tick,newTick)!,tick,newTick):null;
        if(edge!=0){
            int old=v.ActionWidth(tick),size=SizeAt81(grab,at,v,tick,edge);
            if(v.Pen=="line"){
                if(size!=old)proposal=v.WithHits81(v.Actions!,tick,tick,size);
            }else{
                if(size!=old)proposal=v with{Nodes=v.Nodes.Select(n=>n.ResizeRail81(size,true)).ToArray()};
            }
            widthDraft81=(proposal??v).ActionPoint(tick);
            SyncNumbers();
        }
        if(BlockDrag813(proposal==null?null:road.Grid91.Change(v,proposal)??Center813.ActionChange(v,tick,proposal,newTick),release))return;
        actionTip=valid?newTick:null;
        road.InvalidateVisual();
        if(!release)return;
        var shape=proposal;
        DropRoadGrab();
        if(!valid){RoadReport("请选择线上尚未放置 Action 的拍点。",true);return;}
        if(shape==null)return;
        var prior=coords110;
        PathSave("edit",[shape],[]);SelectAction(shape,newTick);
        if(prior?.Path?.Id==shape.Id)OpenAction110(shape,newTick,Math.Max(0,CornerR5.End(shape.Nodes,newTick)-1),at.X);
    }
}
