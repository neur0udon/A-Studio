using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class PreviewSurface {
    internal long? RangeTickR7;
    internal bool BatchR7;
    internal HashSet<(Guid Id,long Tick)> ActionsR7 {get;}=[];
}

internal sealed partial class DesktopWindow {
    int BatchCountR7()=>road.Data!.Selected.Count+road.ActionsR7.Count+
        road.Marked.Count(id=>road.Parts.First(id)<0)+road.Parts.Count;

    bool BeginSelectionR7(PointerPressedEventArgs e,SightPlane plane,Point at){
        if(roadTool!="select"||sliceTick!=null||sliceEdit!=null||trail!=null)return false;
        if(Rolling&&!(dragEventR2&&road.BatchR7&&e.KeyModifiers==KeyModifiers.None))return false;
        if(!Rolling&&PressBatch81(e,plane,at))return true;
        string? gesture=e.KeyModifiers switch{
            KeyModifiers.Shift when FloorSnapR2(plane,road.Data!,at,false,out _)=>"mark-r7",
            KeyModifiers.Control=>"toggle-r7",
            KeyModifiers.None when road.BatchR7||road.RangeTickR7!=null=>"plain-r7",
            _=>null
        };
        if(gesture==null)return false;
        // Recognise a replacement box even if the first movement is a wheel
        // detent. Presses on actual notes still go through batch hit testing.
        if(gesture=="plain-r7"&&!Rolling&&road.BatchR7&&
           PickRoad(plane,at,false) is {Grip:null,Hit:null,Body:null})gesture="box";
        moved110=false;
        roadGrab=new(e.Pointer,MouseButton.Left,e.Timestamp,road.Data!.Frame.Key,plane,at,default,0,
            false,gesture,null,RenderScaling);
        e.Pointer.Capture(road);
        if(e.Pointer.Captured!=road)DropRoadGrab();
        else if(gesture=="box")roadBox=at;
        else if(gesture=="plain-r7"&&road.BatchR7){
            dragSerialR2=book.Serial;lastYDragR2=at.Y;samplePlaneR2=plane;
        }
        return true;
    }

    // Commit a click on release only. A drag on a vertex keeps its old
    // Shift editing gesture and cannot accidentally leave a range marker.
    void TrackSelectionR7(RoadGrab grab,Point at,bool release,ulong stamp){
        if(moved110){
            if(grab.Tool=="plain-r7"){StartBatchDrag81(grab,at,release);return;}
            if(grab.Tool=="mark-r7"&&PickRoadCore(grab.Plane,grab.Start,true,true).Grip is {} pin){
                if(pin is {ActionTick:long t,Shape.Pen:"line"}&&t==pin.Shape.Last&&
                    NodePick108(grab.Plane,pin.Shape,pin.Shape.Nodes.Length-1).Contains(grab.Start))
                    pin=new(pin.Shape,pin.Shape.Nodes.Length-1,0);
                SelectHandle(pin);
                pathGrip=pin;
                roadGrab=grab with{Tool="path-grip"};
                dragSerialR2=book.Serial;lastYDragR2=at.Y;samplePlaneR2=grab.Plane;
                UpdateRoadPointer(roadGrab,at,release);
                return;
            }
            if(release)DropRoadGrab();
            return;
        }
        if(!release)return;
        DropRoadGrab();
        if(stamp-grab.Stamp>400)return;
        if(grab.Tool=="toggle-r7")ToggleSelectionR7(grab.Plane,grab.Start);
        else if(grab.Tool=="plain-r7")ReplaceSelectionR7(grab.Plane,grab.Start);
        else if(FloorSnapR2(grab.Plane,road.Data!,grab.Start,false,out var point))MarkBeatR7(point.Tick);
    }

    void MarkBeatR7(long tick){
        if(tick<0)return;
        CloseCoord110();ResetPile();
        if(road.RangeTickR7 is not long start){
            road.RangeTickR7=tick;
            RefreshRoadTools();road.InvalidateVisual();return;
        }
        SelectTime81(new(start,tick));
    }
    void SelectTime81(TickRangeR7 time){
        var data=road.Data!;
        var rows=data.ByTime.Where(i=>time.Contains(data.Frame.Items[i].Tick)&&
            (road.Air||!data.VisibleNodeR6(i).Elevated)).ToArray();
        StagedSelection(rows);
        foreach(var v in book.Current){
            if(v.First>time.To)break;
            if(v.Last<time.From||!road.Air&&v.Sky)continue;
            if(v.Nodes.Length==1&&time.Contains(v.First))road.Marked.Add(v.Id);
            foreach(int part in time.Segments(v)){
                road.Parts.Toggle(v.Id,part);
                road.Marked.Add(v.Id);
            }
            if(v.Actions!=null)
                foreach(long action in v.Actions)
                    if(time.Contains(action))road.ActionsR7.Add((v.Id,action));
        }
        road.BatchR7=BatchCountR7()!=0;
        RefreshRoadTools();road.InvalidateVisual();
        if(!road.BatchR7)RoadReport("这段时间内没有可选物件。");
    }

    static readonly Pen RangeLineR7=new(Brush("#FFCA62"),2.4);
    void DrawRangeR7(DrawingContext g,SightPlane plane){
        if(road.RangeTickR7 is not long t||t<plane.Start||t>plane.Far||roadTool!="select")return;
        var a=plane.Project(t,0);var b=plane.Project(t,16);
        g.DrawLine(RangeLineR7,a,b);
        g.DrawEllipse(RangeLineR7.Brush,null,a,4,4);
        g.DrawEllipse(RangeLineR7.Brush,null,b,4,4);
    }
}
