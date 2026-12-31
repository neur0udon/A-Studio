using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AStudio;
internal sealed partial class DesktopWindow
{
    readonly record struct HoverNote(RevisionKey Key,SightPlane Plane,long Tick,int X,int Width,Variant Kind,bool Valid);
    Point? hoverPoint,aim;
    HoverNote? brushHover;
    bool previewRolling;
    static readonly Pen HintEdge=new(Brush("#ADDBFFF2"),1);
    static readonly IBrush BadHint=Brush("#49F8535F");

    // Use the identical fitted interval for placement and all preview states.
    bool Spot(SightPlane plane,PerspectiveData data,Point at,string tool,out Shape? note,out Request? request){
        request=null;note=null;
        if(!StageBrush(tool,out var kind)||kind==Variant.AirUC&&!road.Air||
           !SnapBrush110(plane,data,at,tool,kind==Variant.AirUC?8:0,out var spot))return false;
        int x=BrushLeft813(plane,at,spot);
        if(road.Grid91.X(x+roadWidth*.5,roadWidth)!=null)return false;
        note=new Shape(kind,spot.Tick,x,roadWidth);
        request=new(EditKind.Add,spot.Tick,x,roadWidth,kind);
        return true;
    }

    void ClearBrushHover(bool remember=false){
        if(!remember){aim=null;ResizeCursor(false);}
        if(proposal!=null||pathHover!=null||tip!=null){ClearPathGhost();road.InvalidateVisual();}
        hoverPoint=null;
        if(brushHover==null)return;
        brushHover=null;road.PlacementInfo=null;road.InvalidateVisual();
    }
    void RefreshBrushHover(){
        if(RefreshLockedR3())return;
        if(aim is {} here)HoverBrush(here);
        else if(hoverPoint is {} at)HoverBrush(at);
        else if(pathHover is {} cursor)HoverBrush(cursor);
    }
    void HoverBrush(Point at){
        try{
            if(coords110!=null&&(!InspectingR5||roadTool is "select" or "width"))return;
            aim=at;
            if(Rolling&&RefreshLockedR3()){road.InvalidateVisual();return;}
            if(sliceEdit!=null&&CanEditRoad&&!RoadCaptured&&road.IsVisible){
                PreviewPath(road.Plane,sliceEdit.Shape.Pen,at);road.InvalidateVisual();return;
            }
            if(roadTool is "select" or "width"){
                ShowResize(at);return;
            }
            ResizeCursor(false);
            if(!RoadCaptured&&road.IsVisible&&CanMountR8&&PreviewMountR8(road.Plane,at,out _))return;
            if(UsesArrow(roadTool)&&CanPreviewRoad&&!RoadCaptured&&road.IsVisible&&road.Data!=null){
                PreviewArrow(road.Plane,roadTool,at);return;
            }
            if(IsPath(roadTool)&&CanPreviewRoad&&!RoadCaptured&&road.IsVisible&&road.Data!=null){
                PreviewPath(road.Plane,roadTool,at);road.InvalidateVisual();return;
            }
            // The default straight Up can fall back from a path preview to
            // a native brush when the pointer leaves a ground key.
            if(linkSource109!=null)ClearPathGhost();
            if(!CanPreviewRoad||RoadCaptured||!road.IsVisible||road.Data is not {} data||
               !Spot(road.Plane,data,at,roadTool,out var shape,out var request)||shape==null||request==null){
                ClearBrushHover(remember:true);return;
            }
            hoverPoint=at;
            var draft=new HoverNote(data.Frame.Key,road.Plane,shape.Tick,shape.X,shape.Width,shape.Kind,false);
            if(brushHover is {} current&&(current with{Plane=draft.Plane,Valid=false})==draft&&previewRolling==Rolling){
                if(current.Plane!=draft.Plane)brushHover=current with{Plane=draft.Plane};
                return;
            }
            previewRolling=Rolling;
            // Playing is a read-only transport mode. Preview geometry only, and
            // re-run normal command validation on pause and every actual edit.
            bool free=shape.X+shape.Width<=16&&(Rolling&&!ProjectTapR8(request)?
                data.Frame.AppendBlock==null&&(!shape.IsNative||data.Frame.NativeLayers)&&
                shape.Tick>=0&&shape.Tick<=DeskMotion.Limit:
                PlacementR8(data.Frame.Key,request).Enabled);
            brushHover=draft with {Valid=free};
            road.PlacementInfo=$"{BrushX813(shape.X+shape.Width*.5)}  ·  {shape.Tick} t";
            road.InvalidateVisual();
        }catch(ChartEditException){ClearBrushHover();}
    }
    void PaintBrushHover(DrawingContext dc,SightPlane p){
        if(brushHover is not {} hint||hint.Plane!=p||hint.Key!=road.Data?.Frame.Key||
           !CanPreviewRoad||roadGrab!=null||roadWidth!=hint.Width||!StageBrush(roadTool,out var k)||
           k!=hint.Kind||k==Variant.AirUC&&!road.Air)return;
        bool air=hint.Kind==Variant.AirUC;
        int level=air?8:0;
        var a=p.Project(hint.Tick,hint.X,level);
        var b=p.Project(hint.Tick,Math.Min(16,hint.X+hint.Width),level);
        double scale=p.Scale(hint.Tick);
        double h=air?p.AirHeight(scale):p.GroundHeight(scale);
        double inset=Math.Min((b.X-a.X)*.08,1.5);
        var rect=new Rect(a.X+inset,a.Y-h*(air?1:.5),Math.Max(1,b.X-a.X-2*inset),h);
        if(air){
            rect=p.AirRect(rect.X,a.Y,rect.Width,scale);
            double mid=(hint.X+Math.Min(16,hint.X+hint.Width))*.5;
            if(!Rolling)dc.DrawLine(hint.Valid?HintEdge:RoadBad,p.Project(hint.Tick,mid,8),p.Project(hint.Tick,mid));
        }
        using var cap91=dc.PushTransform(air?Matrix.Identity:p.FaceTransform91(scale,ref rect));
        using(dc.PushOpacity(hint.Valid?.49:.20)){
            if(air){
                if(AirDiagonal.Build(p,hint.Tick,hint.X,Math.Min(16-hint.X,hint.Width),8,1,true,out var arrow))
                    arrow.Paint(dc,false,road.ArrowPreviewTime(p));
            }else NoteSkin.Draw(dc,hint.Kind,hint.Width,rect);
        }
        dc.DrawRectangle(hint.Valid?null:BadHint,hint.Valid?HintEdge:RoadBad,rect,2,2);
        if(!hint.Valid)dc.DrawLine(RoadBad,rect.BottomLeft,rect.TopRight);
    }
}
