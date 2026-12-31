using Avalonia;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow {
    sealed record FragmentR5(InkPath Path,bool Selected,bool Custom);
    FragmentR5[]? dragPiecesR5;
    InkPath[]? movingR5;
    // Undo restores the same immutable paths. Retain the local-to-original
    // segment offset without adding transient UI data to the project log.
    sealed record SourcePartR5(InkPath Before,int Offset);
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<InkPath,SourcePartR5> partOriginsR5=new();
    int ReboundPartR5(InkPath before,InkPath after,int index){
        if(partOriginsR5.TryGetValue(before,out var undo)&&ReferenceEquals(undo.Before,after))index+=undo.Offset;
        if(partOriginsR5.TryGetValue(after,out var redo)&&ReferenceEquals(redo.Before,before))index-=redo.Offset;
        return Math.Clamp(index,0,Math.Max(0,after.Nodes.Length-2));
    }

    // Partition just once per gesture, before changing anything in the
    // journal. Independent runs get separate ids on release, never on hover.
    FragmentR5[] FragmentsR5(){
        var pieces=new List<FragmentR5>();
        int count=0;
        foreach(var v in book.Current){
            if(!road.Marked.Contains(v.Id))continue;
            var indices=road.Parts.Picks(v.Id);
            if(indices.Length==0||!road.Air&&v.Sky)throw new InvalidOperationException("请重新选择线段。");
            bool custom=v.Pen=="line"||v.Pen=="crush"&&(road.XAxis108!=null||v.Nodes.Any(n=>n.CenterX!=null));
            foreach(var (run,piece) in CutR5.Pieces(v,indices))pieces.Add(new(piece,run.Selected,custom));
            count+=indices.Length;
        }
        if(count!=road.Parts.Count)throw new InvalidOperationException("选中段已变化，请重选。");
        return [..pieces];
    }
    bool DeletePartsR5(){
        if(road.Parts.Count==0)return false;
        if(StageRouter.Control.Selection.Length!=0)throw new InvalidOperationException("请分开选择线稿和原谱音符。");
        var kept=new HashSet<Guid>();
        var put=new List<InkPath>();
        foreach(var f in FragmentsR5()){
            if(f.Selected)continue;
            var v=f.Path;
            put.Add(kept.Add(v.Id)?v:v with{Id=Guid.NewGuid()});
        }
        int count=road.Parts.Count;
        PathSave("edit",[..put],[..road.Marked.Except(kept)]);
        RoadReport($"已删除 {count} 段 · {PlayHint("history.undo")} 撤销");
        return true;
    }
    void MovePartsR5(RoadGrab grab,Point at,bool release,InkPath path,double anchor,double z){
        var pieces=dragPiecesR5??=FragmentsR5();
        int index=Segment110(path,-1,grab.Start,grab.Plane);
        var pivot=path.Nodes[index];
        var (dx,dt)=DragDelta(grab,at,anchor,z,pivot.Tick,out double exact);
        double low=-double.MaxValue,high=double.MaxValue;
        bool fractional=true;
        foreach(var f in pieces){
            if(!f.Selected)continue;
            var (min,max)=CutR5.Limits(f.Path,f.Custom,road.XAxis108?.Min??0,road.XAxis108?.Max??16);
            low=Math.Max(low,min);high=Math.Min(high,max);
            dt=Math.Clamp(dt,-f.Path.First,DeskMotion.Limit-f.Path.Last);
            fractional&=f.Custom;
        }
        double shift=dx;
        if(fractional&&exact!=0&&road.XAxis108 is {} axis){
            shift=(axis.SnapCentre(pivot.AxisX+exact,pivot.Width)??pivot.AxisX)-pivot.AxisX;
            if(shift*exact<=0)shift=0;
        }
        shift=CutR5.ClampShift(shift,low,high,fractional);
        var moved=shift==0&&dt==0?null:pieces.Where(f=>f.Selected)
            .Select(f=>CutR5.Shift(f.Path,shift,dt,f.Custom)).ToArray();
        int step=0;
        string? issue=null;
        if(moved!=null)foreach(var f in pieces){
            if(!f.Selected)continue;
            var part=moved[step++];
            issue=road.Grid91.Change(f.Path,part)??Center813.PathChange(f.Path,part);
            if(issue!=null)break;
        }
        if(BlockDrag813(issue,release))return;
        movingR5=moved;proposal=null;
        road.InvalidateVisual();
        if(!release)return;
        var prior=InspectingR5?coords110:null;
        DropRoadGrab();
        if(moved==null)return;
        // Preserve the original id on the first moved run per path, so a
        // pinned single-segment editor can rebind after an atomic save.
        var kept=new HashSet<Guid>();
        int cursor=0;
        var put=new List<InkPath>(pieces.Length);
        foreach(var f in pieces){
            if(!f.Selected){put.Add(f.Path with{Id=Guid.NewGuid()});continue;}
            var v=moved[cursor];
            if(!kept.Add(v.Id))v=v with{Id=Guid.NewGuid()};
            moved[cursor++]=v;put.Add(v);
        }
        PathSave("edit",[..put],[]);
        for(int i=0;i<moved.Length;i++)moved[i]=book.Saved813(moved[i]);
        if(moved.Length==1&&moved[0].Nodes.Length==2)partOriginsR5.Add(moved[0],new(path,index));
        foreach(var v in moved)
            for(int j=0;j<v.Nodes.Length-1;j++)road.Parts.Toggle(v.Id,j);
        SyncPartsR5();
        if(road.Parts.Count==1&&prior?.Path?.Id==path.Id)OpenSegment110(moved[0],0,at.X);
    }

    InkPath[]? fieldGhostR5;
    // The two fields on a clicked body edit a segment. A click on an
    // existing vertex still intentionally edits the shared vertex itself.
    bool EditPartFieldsR5(CoordEdit110 item,InkPath path,PenNode a,PenNode? b,bool commit){
        if(item.Pin>=0||item.Input!=null||item.Last>=0||path.Nodes.Length<3||b==null)return false;
        int i=item.Start;
        bool left=i>0&&item.A!=a;
        bool right=i+2<path.Nodes.Length&&item.B!=b;
        if(!left&&!right)return false;
        // Keep any untouched shared end connected. If it is subsequently
        // moved as well, the remaining boundary is split by that same rule.
        int first=left?i:0,end=right?i+1:path.Nodes.Length-1;
        var parts=CutR5.Pieces(path,Enumerable.Range(first,end-first));
        int local=i-first;
        var basePath=parts.Single(x=>x.Run.Selected).Path;
        var edited=AirUnits110.Edit(basePath,local,left?a with{Curve=0,HideLineR8=false}:a,b,bend110);
        if(!commit){
            fieldGhostR5=[edited];
            QueueCoord110();
            return true;
        }
        var rest=parts.Where(x=>!x.Run.Selected).Select(x=>x.Path with{Id=Guid.NewGuid()}).ToArray();
        StorePath110(item with{Start=local},edited,also:rest);
        partOriginsR5.Add(edited,new(path,first));
        return true;
    }
    void PaintMovingR5(DrawingContext g,SightPlane p){
        var preview=movingR5??fieldGhostR5;
        if(preview==null)return;
        using var alpha=g.PushOpacity(.61);
        int a=0,b=0,c=0,d=0;
        foreach(var piece in preview)
            road.DrawInk(g,p,piece with{Id=Guid.Empty},true,ref a,ref b,ref c,ref d);
    }
}
