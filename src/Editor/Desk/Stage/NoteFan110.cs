using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // Only a completed, stationary right click may change the inspected note.
    // A drag uses the creation wheel without disturbing the current selection.
    bool InspectNote110(SightPlane plane,Point at){
        if(trail!=null||sliceTick!=null||sliceEdit!=null||fillStart108!=null)return false;
        var pick=PickRoad(plane,at,true);
        var grip=pick.Grip;
        if(grip==null&&pick.Hit is not {Direct:true}&&pick.Body is {} owner)grip=new(owner,-1,0);
        if(grip==null&&pick.Hit is not {Direct:true})return false;
        if(!CanEditRoad||book.Error!=null)return true;
        if(grip!=null)SelectHandle(grip);
        else StagedSelection([pick.Hit!.Value.Index]);
        ShowCoord110(at,grip,pick.Hit);
        return true;
    }

    // Match a clicked cap by index even if it was authored off-grid. For a
    // body, sample its actual projection, then snap just that point in time.
    long? InspectorBeat110(Grip grip,Point at){
        var path=grip.Shape;
        if(path.Pen is not ("line" or "airhold" or "crush"))return null;
        if(grip.ActionTick is long t)return t;
        if(grip.Node>=0)return path.Nodes[grip.Node].Tick;
        if(!ContactR5(path,road.Plane,at,false,out var tick,out int segment,out _))
            tick=PerspectiveGeometry.AtY(road.Plane,at.Y,8);
        else if(segment>0&&path.Nodes[segment-1].Tick==path.Nodes[segment].Tick)
            return path.Nodes[segment].Tick;
        return Math.Clamp(road.Data!.Grid.Snap(tick,session.Divisions),path.First,path.Last);
    }
    static SkySpot109 InspectorSpot110(CoordEdit110 item){
        var path=item.Path!;
        var tick=item.Action??(item.Pin>=0?path.Nodes[item.Pin].Tick:item.Beat??item.B?.Tick??item.A.Tick);
        int end=item.Last>=0?item.Last:Math.Min(item.Start+1,path.Nodes.Length-1);
        int preferred=item.Pin;
        if(preferred<0&&item.Last<0&&item.Action==null)
            preferred=tick==path.Nodes[end].Tick?end:item.Start;
        return Spot109(path,Math.Clamp(tick,path.Nodes[item.Start].Tick,path.Nodes[end].Tick),preferred);
    }
    void InspectorCommand110(string id){
        FlushCoord110();
        if(invalidCoord110||coords110 is not {} item||!CoordLive110(item))return;
        // Re-read the path after flushing. The panel can outlive multiple
        // saved revisions, including changed endpoints and action ticks.
        CloseCoord110(true);
        try{
            if(item.Path is not {} path)return;
            if(id=="owner"){
                SelectPath(path);OpenSegment110(path,item.Start,0,-1,item.Action);return;
            }
            if(ArrowGlyph.Valid(path.Pen)){
                int code=id[^1]-'0';
                ApplyArrow109(path,code);
                if(code<4&&book.Current.FirstOrDefault(v=>v.Id==path.Id) is {} updated)
                    OpenSegment110(updated,0,0,0);
                return;
            }
            if(id=="extend"&&path.Pen is "slide" or "line" or "crush"){
                ExtendOnceR7(path);return;
            }
            if(path.Pen is not ("line" or "airhold" or "crush"))return;
            var spot=InspectorSpot110(item);
            if(roadTool!="select")ChangeRoadTool("select");
            var point=PreviewSurface.ActionBox(road.Plane,path,spot.Tick).Center;
            ApplySky109(spot,point,id);
            if(id is "toggle" or "switch" or "drop" or "split"){
                var active=id=="toggle"&&!spot.ContainsHit?item with{Action=spot.Tick}:item;
                RestorePathCardR5(active);
            }
        }catch(Exception error){RoadReport(error.Message,true);}
    }
}
