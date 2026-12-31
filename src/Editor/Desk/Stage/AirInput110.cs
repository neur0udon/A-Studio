using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // Snapshots are ephemeral. Nothing is added to the book until Enter or
    // the apply button. In particular a held first point stays a single draft.
    sealed record PendingInput110(string Tool,InkPath? Trail,long? Locked,Grip? Editing,
        bool BlankHead=false,bool BlankTail=false,bool Place=true);
    bool InputCurrent110(PendingInput110 input)=>roadTool==input.Tool&&ReferenceEquals(input.Trail,trail)&&
        input.Locked==sliceTick&&ReferenceEquals(input.Editing,sliceEdit)&&book.Error==null&&road.Air;

    void ApplyInput110(CoordEdit110 item,PendingInput110 input,PenNode a,PenNode? b,bool commit){
        if(item.Path is not {} path){
            var request=new Request(EditKind.Add,a.Tick,a.X,a.Width,Variant.AirUC);
            var allowed=StageRouter.Control.Can(item.Key,request);
            if(!allowed.Enabled)throw new InvalidDataException(allowed.Reason);
            if(commit)StageCommit(request,item.Key,a);
            return;
        }
        if(path.Id==Guid.Empty)throw new InvalidDataException("请重新选择落点。");
        InkPath changed;
        if(input.BlankTail&&b!=null){
            var end=PenCurve.Bend(path.Pen,b.Value,bend110);
            changed=path with{Nodes=[a,end]};
            changed.Validate();
        }else if(b==null&&path.Nodes.Length==1&&path.Pen is "line" or "airhold"){
            changed=path with{Nodes=[a]};
            if(!commit)coordInfo110.Text="只填起点可继续画线。填好两端可直接落笔。";
        }else{
            changed=AirUnits110.Edit(path,item.Start,a,b,bend110,item.Last);
            if(!commit&&input.BlankTail&&b==null&&path.Pen=="crush")
                coordInfo110.Text="只填起点会保存单点，填好两端可直接画线。";
        }
        if(!commit)return;
        if(input.Editing is {} handle){
            ApplySliceChange(handle,changed);
        }else if(ArrowGlyph.Valid(changed.Pen)){
            PathSave("edit",[changed],[]);SelectPath(changed);
        }else{
            if(input.Trail is {} prev&&prev.Id==changed.Id&&prev.Nodes.SequenceEqual(changed.Nodes))
                return;
            CommitStroke109(changed);
        }
    }
    // A click or Tab pins a live value and opens its actual editor directly.
    // Clicking a middle node edits the incoming segment. Clicking a tip can
    // adjust the two outer ends atomically without rebuilding the other nodes.
    bool OpenCell110(AirBar110 bar,int col,int k){
        if(!CanEditRoad||RoadCaptured||!road.Air||!AirBrushAvailableR5||!ValidBar110(bar))return false;
        if(InspectingR5){
            FlushCoord110();
            if(invalidCoord110||!ValidBar110(bar))return false;
        }
        var path=bar.Source;
        var key=session.Doc.View.Key;
        int slot=k;
        var bounds=BarArea110(road.Plane,bar);
        double align=bounds.Center.X<road.Bounds.Width*.5?road.Bounds.Width:0;
        var draft=bar.Menu?null:new PendingInput110(roadTool,trail,sliceTick,sliceEdit,Place:sliceEdit==null);
        // Keep the proposal stable while the focus moves out of the preview.
        ClearBrushHover();
        if(bar.Act is long act&&path!=null){
            int first=Math.Max(0,CornerR5.End(path.Nodes,act)-1);
            if(bar.Menu)SelectAction(path,act);
            OpenCoord110(new(key,book.Serial,path,-1,first,act,path.ActionPoint(act),
                null,"Air Action",true,false,draft),align);
        }else if(path!=null){
            if(path.Id==Guid.Empty)path=path with{Id=Guid.NewGuid()};
            var nodes=path.Nodes;
            bool option=nodes.Length==1&&bar.Tail!=null;
            int first=0,last=nodes.Length-1;
            if(col==1&&bar.Middle!=null){
                last=bar.Index;first=last-1;
            }
            if(col!=0)slot+=4;
            var a=nodes[first];
            PenNode? b=last>first?nodes[last]:option?(path.Pen=="line"?PenNode.Line(a.Tick,a.AxisX,a.HeightZ,airCurve):a with{Curve=CurveFor(path.Pen)}):null;
            if(draft!=null)draft=draft with{BlankHead=bar.Head.Left==null,BlankTail=option};
            OpenCoord110(new(key,book.Serial,path,-1,first,null,a,b,bar.Name,true,false,draft,
                last>first+1?last:-1),align);
        }else{
            var p=bar.Head;
            var a=new PenNode(p.Tick!.Value,0,(int)p.Width!.Value).WithLaneR6(p.Left!.Value,(int)p.Width!.Value);
            OpenCoord110(new(key,book.Serial,null,bar.Row,0,null,a,null,bar.Name,true,false,draft),align);
        }
        if(coords110!=null&&values110[slot] is {} box){
            // ScrollViewer materializes its content on the first layout pass.
            // Focus must target the attached input, before the first keystroke.
            coordCard110.UpdateLayout();
            box.Focus(NavigationMethod.Tab);box.SelectAll();
        }
        return true;
    }
}
