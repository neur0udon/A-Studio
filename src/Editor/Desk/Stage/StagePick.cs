using Avalonia;
using Avalonia.Input;
namespace AStudio;

internal sealed partial class DesktopWindow
{
    Guid[] pathStack=[];
    readonly List<InkPath> pickCandidates815=[];
    int PileSize=>roadStack.Length+pathStack.Length;
    void ResetPile(){roadStack=[];pathStack=[];}
    static readonly Lazy<Cursor> SpanCursor=new(()=>new Cursor(StandardCursorType.SizeWestEast));
    void ResizeCursor(bool enabled){
        var next=enabled?SpanCursor.Value:null;
        if(road.Cursor!=next)road.Cursor=next;
    }
    readonly record struct Pick(Grip? Grip,RoadHit? Hit,InkPath? Body);
    // Prefer the most recently edited direct hit. When edits are tied or
    // unavailable, follow the same layer and path order as PreviewSurface.
    enum PickLayer { Padding, Hold, Slide, Cap, Native, Air }
    RoadHit? FrontRowR6(PerspectiveData data,RoadHit[] found){
        if(found.Length==0)return null;
        var first=found[0];
        if(!first.Direct)return first;
        int newest=book.LastRowEdit(first.Index);
        foreach(var hit in found){
            if(!hit.Direct)break;
            int order=book.LastRowEdit(hit.Index);
            if(order>newest){first=hit;newest=order;continue;}
            if(order<newest||hit.Node.Elevated!=first.Node.Elevated)continue;
            // Native notes are painted back-to-front. For identical keys keep
            // an editable copy reachable even when its template is read-only.
            if(hit.Node.Tick<first.Node.Tick){first=hit;continue;}
            if(hit.Node.Tick!=first.Node.Tick)continue;
            bool same=hit.Bounds==first.Bounds;
            if(same&&data.Frame.Items[hit.Index].Reference!=null&&
               (data.Frame.Items[first.Index].Reference==null||hit.Index>first.Index))first=hit;
            else if(!same&&hit.Index<first.Index)first=hit;
        }
        return first;
    }
    Pick PickRoad(SightPlane plane,Point at,bool remember)=>
        PickRoadCore(plane,at,remember,roadTool=="width");
    // A hidden control point has no rectangular key. Keep its full editing
    // target for explicit resize / node drags, or as a fallback in empty
    // space. The drawn ribbon owns the rest, including the outgoing segment.
    static bool GuidePadding(SightPlane plane,Point at,Grip grip){
        var n=grip.Shape.Nodes[grip.Node];
        var center=plane.Project(n.Tick,n.AxisX);
        double dx=center.X-at.X,dy=center.Y-at.Y;
        return dx*dx+dy*dy>16&&!(grip.Edge!=0&&Math.Abs(dy)<=1.5);
    }
    Pick PickRoadCore(SightPlane plane,Point at,bool remember,bool handles)=>
        PickRoadFiltered(plane,at,remember,handles,false);
    Pick PickRoadFiltered(SightPlane plane,Point at,bool remember,bool handles,bool batchOnly){
        var data=road.Data!;
        var rows=PerspectiveGeometry.Hits(data,plane,at,road.Air);
        // Only a drag of an existing selection filters the candidates.
        // Ordinary clicks and the pile still see every overlapping object.
        if(batchOnly&&rows.Length>0)rows=Array.FindAll(rows,r=>data.Selected.Contains(r.Index));
        var front=FrontRowR6(data,rows);
        Pick best=new(null,front,null);
        var layer=front is {Direct:true}?PickLayer.Native:PickLayer.Padding;
        int newest=front is {Direct:true} native?book.LastRowEdit(native.Index):0;
        Grip? fallback=null;
        InkPath? hiddenEnd=null;
        int fallbackOrder=-1;
        List<Guid>? ids=remember?new():null;
        data.PathTimes815.Collect(plane.Start,plane.Far,pickCandidates815);
        foreach(var path in pickCandidates815){
            if(path.Sky&&!road.Air)continue;
            if(batchOnly&&!road.Marked.Contains(path.Id)&&road.ActionsR7.Count==0)continue;
            int order=book.LastPathEdit(path.Id);
            if(!remember&&order<newest&&hiddenEnd==null)continue;
            var grip=GripAtR6(plane,at,path,handles,out bool controlOnly);
            if(batchOnly&&grip!=null&&!SelectedAnchor81(path,grip,at,plane))grip=null;
            bool tail=path.Pen=="slide"&&grip?.Node==path.Nodes.Length-1&&path.Nodes[^1].Guide;
            bool padding=controlOnly&&grip!=null&&GuidePadding(plane,at,grip);
            if(padding){
                if(!BodyContainsR6(plane,at,path)){
                    ids?.Add(path.Id);
                    if(order>=fallbackOrder){fallback=grip;fallbackOrder=order;}
                    continue;
                }
                grip=null;
            }
            var candidate=path.Sky?PickLayer.Air:grip!=null?PickLayer.Cap:
                path.Pen=="slide"?PickLayer.Slide:PickLayer.Hold;
            if(!remember&&order==newest&&candidate<layer)continue;
            if(grip==null&&!padding&&!BodyContainsR6(plane,at,path))continue;
            if(batchOnly&&grip==null&&!SelectedAnchor81(path,null,at,plane))continue;
            ids?.Add(path.Id);
            // A shared head has no cap. Its grip remains reachable via the
            // stack, but the preceding visible tail owns a direct click.
            if((grip is {Node:0,ActionTick:null}||padding)&&path.SharedHead813&&best.Grip is {} owner&&
               SharedCaps813.Match(owner.Shape,path))continue;
            // The new restart is the inverse case. Loading order and edits
            // to the previous curve must not bury the new visible head.
            if(tail&&best.Grip is {Node:0} head&&SharedCaps813.RestartsAt(path,head.Shape))continue;
            bool restart=hiddenEnd!=null&&grip is {Node:0}&&SharedCaps813.RestartsAt(hiddenEnd,path);
            if(!restart&&(order<newest||order==newest&&candidate<layer))continue;
            best=new(grip,null,grip==null?path:null);
            hiddenEnd=tail?path:null;
            newest=order;
            layer=candidate;
        }
        if(remember){
            roadStack=rows.Select(n=>n.Index).ToArray();
            pathStack=ids!.ToArray();
        }
        return layer==PickLayer.Padding&&fallback!=null?new(fallback,null,null):best;
    }
    void ShowResize(Point at){
        if(!CanEditRoad||book.Error!=null||RoadCaptured||roadTool is not ("select" or "width")){
            ResizeCursor(false);return;
        }
        var picked=PickRoad(road.Plane,at,false);
        ResizeCursor(picked.Grip is {Edge:not 0}||picked.Hit is {Edge:not 0} note&&
                     road.Data!.Frame.Items[note.Index].Reference!=null);
    }
    void CyclePile(){
        if(PileSize<2)return;
        int pos=StageRouter.Control.Selection is [var row]?Array.IndexOf(roadStack,row):-1;
        if(road.Marked.Count==1){
            int k=Array.IndexOf(pathStack,road.Marked.First());
            if(k>=0)pos=roadStack.Length+k;
        }
        int next=(pos+1)%PileSize;
        if(next<roadStack.Length)StagedSelection([roadStack[next]]);
        else if(book.Current.FirstOrDefault(v=>v.Id==pathStack[next-roadStack.Length]) is {} target)
            SelectPath(target);
        else{ResetPile();RefreshRoadTools();}
        RefreshBrushHover();
    }
}
