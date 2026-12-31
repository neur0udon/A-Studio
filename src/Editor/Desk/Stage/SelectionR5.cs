namespace AStudio;

// Keep a path id for operations on a whole stroke (e.g. placing an Action),
// with an optional finer selection for highlighting and segment edits.
internal sealed partial class PreviewSurface {
    internal PartSetR5 Parts {get;}=new();
    internal (Guid Id,int Start)? MarkedPartR5=>Parts.Active;
    internal void ClearMarksR5(){
        Marked.Clear();MarkedAction=null;Parts.Clear();RangeTickR7=null;BatchR7=false;ActionsR7.Clear();
    }
    internal void UnmarkR5(Guid id){
        Marked.Remove(id);Parts.Remove(id);
        if(MarkedAction?.Id==id)MarkedAction=null;
        ActionsR7.RemoveWhere(a=>a.Id==id);
    }
    internal void SelectPartR5(InkPath path,int start){
        if(path.Pen is not ("line" or "slide" or "crush" or "hold" or "airhold")||start<0||start>=path.Nodes.Length-1||
           Marked.Count!=1||!Marked.Contains(path.Id)||MarkedAction!=null)return;
        Parts.SetOnly(path.Id,start);
        InvalidateVisual();
    }
    internal int PartR5(InkPath path)=>Parts.First(path.Id);
}

internal sealed partial class DesktopWindow {
    void SyncPartsR5(){
        road.Marked.Clear();road.Marked.UnionWith(road.Parts.Ids);
        road.MarkedAction=null;
        road.BatchR7=road.Parts.Count>1;
        RefreshRoadTools();road.InvalidateVisual();
    }
}
