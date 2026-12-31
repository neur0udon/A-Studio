using Avalonia;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // A segment is the unit of selection for a stroke. An Action can be
    // selected independently without making its parent a delete target.
    void ToggleSelectionR7(SightPlane plane,Point at){
        var pick=PickRoad(plane,at,true);
        var path=pick.Grip?.Shape??pick.Body;
        if(path==null&&pick.Hit==null)return;
        CloseCoord110();CloseArrowMenu();
        road.RangeTickR7=null;
        if(road.MarkedAction is {} old){
            road.UnmarkR5(old.Id);
            road.ActionsR7.Add(old);
        }
        var data=road.Data!;
        if(pick.Grip?.ActionTick is long when){
            var key=(path!.Id,when);
            if(!road.ActionsR7.Remove(key))road.ActionsR7.Add(key);
        }else if(path!=null){
            if(path.Nodes.Length<2){
                if(!road.Marked.Remove(path.Id))road.Marked.Add(path.Id);
            }else{
                int part=Segment110(path,pick.Grip?.Node??-1,at,plane);
                if(road.Marked.Contains(path.Id)&&road.Parts.First(path.Id)<0)
                    for(int i=0;i<path.Nodes.Length-1;i++)road.Parts.Toggle(path.Id,i);
                road.Parts.Toggle(path.Id,part);
                if(road.Parts.First(path.Id)<0)road.Marked.Remove(path.Id);
                else road.Marked.Add(path.Id);
            }
        }else if(pick.Hit is {} hit){
            var rows=StageRouter.Control.Selection.ToList();
            if(!rows.Remove(hit.Index))rows.Add(hit.Index);
            StageRouter.Control.SelectAt(data.Frame.Key,false,[..rows]);
            data.Selected.Clear();data.Selected.UnionWith(rows);
        }
        road.BatchR7=BatchCountR7()!=0;
        RefreshRoadTools();road.InvalidateVisual();
    }

    void ReplaceSelectionR7(SightPlane plane,Point at){
        var pick=PickRoad(plane,at,true);
        var grip=pick.Grip;
        if(grip==null&&pick.Body is {} v)grip=new(v,-1,0);
        if(grip!=null)SelectHandle(grip);
        else if(pick.Hit is {} hit)StagedSelection([hit.Index]);
        else {StagedSelection([]);ResetPile();return;}
        ShowCoord110(at,grip,pick.Hit);
    }
}
