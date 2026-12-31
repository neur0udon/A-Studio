namespace AStudio;

internal sealed partial class DesktopWindow {
    bool JoinSelection81(out InkPath? before,out InkPath? after){
        before=after=null;
        if(roadTool!="select"||road.Marked.Count!=2||road.Parts.Count!=2||
           road.RangeTickR7!=null||road.ActionsR7.Count!=0||road.MarkedAction!=null||
           StageRouter.Control.Selection.Length!=0||trail!=null||sliceTick!=null||fillStart108!=null)return false;
        foreach(var shape in book.Current){
            if(!road.Marked.Contains(shape.Id))continue;
            if(shape.Pen!="slide")return false;
            if(before==null)before=shape;
            else{after=shape;break;}
        }
        if(before==null||after==null)return false;
        if(before.First>after.First)(before,after)=(after,before);
        return road.Parts.Has(before.Id,before.Nodes.Length-2)&&road.Parts.Has(after.Id,0);
    }

    void JoinSlides81(bool guide){
        if(RoadCaptured||Rolling||overview.Dragging||roadTool!="select")return;
        if(!JoinSelection81(out var a,out var b)||a==null||b==null){
            RoadReport("用 Ctrl + 左击选中前一条 Slide 的末段和后一条的首段。",true);return;
        }
        var joint=a.Nodes[^1];
        if(!SameSiteR8(joint,b.Nodes[0])){
            RoadReport("两条 Slide 的接点需要时间、中心 X 和键宽都相同。",true);return;
        }
        if(b.Ex){
            RoadReport("合并会去掉后一条的 EX 起点，请先取消该 EX。",true);return;
        }
        if(OccupiedMountR8(joint,out _)||book.Current.Any(p=>p.First==joint.Tick&&
           (p.Pen=="airhold"&&SameSiteR8(joint,p.Nodes[0])||
            p.Pen=="line"&&AirHeads110.KeyX(p.Nodes[0].AxisX)==AirHeads110.KeyX(joint.AxisX)))){
            RoadReport("接点上有 AIR，合并会去掉它的底键。请先移开 AIR。",true);return;
        }
        // Section-specific easing and line visibility belong to the arriving
        // node. Preserve the first ending and discard only the duplicate start.
        InkPath merged=a with{Nodes=[..a.Nodes[..^1],joint with{Guide=guide},..b.Nodes[1..]]};
        merged.Validate();
        PathSave("edit",[merged],[b.Id]);
        RoadReport(guide?"Slide 已合并 · 接点为控制点":"Slide 已合并 · 接点为中继点");
    }
}
