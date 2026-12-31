using Avalonia;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow
{
    InkPath? cancelTrailR5,firstCrushR5;
    bool cancelHotR5;
    void FinishCancelR5(InkPath pending){
        bool accept=cancelHotR5&&ReferenceEquals(trail,pending);
        DropRoadGrab();
        if(!accept)return;
        // An isolated Crush hit is already durable. Never remove a point
        // brought into the tool by resuming a previously saved stroke.
        if(ReferenceEquals(firstCrushR5,pending)){
            if(!CanEditRoad){RoadReport("请暂停后取消这个 Crush 起点。",true);return;}
            PathSave("edit",[],[pending.Id]);
        }else EndPath();
        RefreshRoad();
    }
}

internal static partial class WheelPaint
{
    internal static void CancelR5(DrawingContext dc,Point at,double width,double height,bool active){
        var center=new Point(Math.Clamp(at.X+(at.X+89<=width?51:-51),34,Math.Max(34,width-34)),
            Math.Clamp(at.Y,19,Math.Max(19,height-19)));
        dc.DrawLine(Track,at,center);
        dc.DrawEllipse(Honey,null,at,4,4);
        dc.DrawRectangle(active?Mint:Panel,Hair,new Rect(center.X-30,center.Y-15,60,30),5,5);
        Caption(dc,center,"取消",15,active?Navy:Light);
    }
}
