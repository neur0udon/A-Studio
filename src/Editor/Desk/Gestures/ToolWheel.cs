using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DeskCanvas
{
    sealed record ToolGrab(IPointer Pointer,MouseButton Button,ulong Time,InputRouter Router,
        RevisionKey Revision,Viewport View,double Scale,Point Start,Point Center,double Radius);
    static readonly string[] Slots=["select","ex","fl","dm","place","width","box","grid"];
    ToolGrab? toolGrab;
    int hoverSlot=-1;
    internal Action<string>? SwitchTool;
    internal Func<bool>? PrepareWheel;
    internal bool WheelPending {get;private set;}
    internal bool WheelEngaged=>toolGrab!=null;
    internal bool WheelActive=>WheelEngaged&&!WheelPending;
    internal bool NativeWheel=>session.Doc.View.NativeLayers&&toolGrab?.Button==MouseButton.Right;
    internal string? WheelTarget=>WheelActive&&hoverSlot>=0?
        NativeWheel&&hoverSlot==4?"tap":NativeWheel&&hoverSlot==5?"air":Slots[hoverSlot]:null;
    internal bool ShowGrid {get;private set;}=true;
    internal Rect WheelBounds{
        get{
            if(toolGrab is not {} w)return default;
            double r=w.Radius+7;
            return new Rect(w.Center.X-r,w.Center.Y-r,r*2,r*2);
        }
    }
    void SetupTools(){
        session.ChangedDocument+=CancelWheel;
        PointerCaptureLost+=(_,e)=>{if(toolGrab?.Pointer==e.Pointer)CancelWheel();};
    }
    static bool InvokeWheel(PointerPressedEventArgs e,PointerPointProperties p)=>
        ((e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)&&p.PointerUpdateKind==PointerUpdateKind.RightButtonPressed&&
            p.IsRightButtonPressed&&!p.IsLeftButtonPressed&&!p.IsMiddleButtonPressed)||
        (e.KeyModifiers==KeyModifiers.None&&p.PointerUpdateKind==PointerUpdateKind.MiddleButtonPressed&&
            p.IsMiddleButtonPressed&&!p.IsRightButtonPressed&&!p.IsLeftButtonPressed);
    void StartWheel(PointerPressedEventArgs e){
        e.Handled=true;
        try{
            if(Current() is not {} view||!view.Contains(Pixel(e))||session.Router.Captured||
                !session.Router.Control.Preview.IsEmpty||PrepareWheel?.Invoke()!=true)return;
            Focus();EdgeHint(false);
            if(Current()!=view||Timeline?.Dragging==true||session.Router.Captured)return;
            var pt=e.GetPosition(this);
            double radius=Math.Min(135,Math.Min(Bounds.Width,Bounds.Height)*.5-8);
            if(radius<62){
                session.Notify("写谱区太小，放大窗口后可使用工具轮盘。");return;
            }
            double edge=radius+7;
            var center=new Point(Math.Clamp(pt.X,edge,Bounds.Width-edge),Math.Clamp(pt.Y,edge,Bounds.Height-edge));
            bool middle=e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed;
            toolGrab=new(e.Pointer,middle?MouseButton.Middle:MouseButton.Right,e.Timestamp,
                session.Router,session.Doc.View.Key,view,Scale,pt,center,radius);
            WheelPending=!middle&&e.KeyModifiers==KeyModifiers.None;
            hoverSlot=-1;
            e.Pointer.Capture(this);
            if(e.Pointer.Captured!=this)CancelWheel();
            InvalidateVisual();
        }catch(Exception ex){CancelWheel();session.Error(ex);}
    }
    bool ValidWheel(ToolGrab w)=>w.Pointer.Captured==this&&w.View==Current()&&w.Scale==Scale&&
        w.Router==session.Router&&w.Revision==session.Doc.View.Key&&!w.Router.Captured&&
        w.Router.Control.Pattern==null&&w.Router.Control.Preview.IsEmpty&&session.Viewing==null&&
        Timeline?.Dragging!=true;
    internal void ToggleGrid(){ShowGrid=!ShowGrid;InvalidateVisual();}
    int PickSlot(ToolGrab w,Point p){
        if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||!new Rect(Bounds.Size).Contains(p))return -1;
        // Near a boundary, the ring is inset into the visible canvas. Either the
        // original press or the rendered hub cancels it. Hit the shown sectors.
        return Sector(p,w.Start,w.Center,w.Radius);
    }
    internal static int Sector(Point p,Point start,Point center,double radius){
        var v=p-center;
        static double Norm(Point d)=>Math.Sqrt(d.X*d.X+d.Y*d.Y);
        if(Norm(p-start)<=18.000001||Norm(v)<=Math.Max(18,radius*.29))return -1;
        double direction=Math.Atan2(v.X,-v.Y);
        return ((int)Math.Floor(direction*4/Math.PI+.5)+8)%8;
    }
    void TrackWheel(PointerEventArgs e,bool release){
        if(toolGrab is not {} w)return;
        e.Handled=true;
        if(e.Pointer!=w.Pointer||e.Timestamp<w.Time)return;
        try{
            var p=e.GetCurrentPoint(this);
            if(!ValidWheel(w)||!new Rect(Bounds.Size).Contains(p.Position)||
               !double.IsFinite(p.Position.X)||!double.IsFinite(p.Position.Y)||
               (!release&&!(w.Button==MouseButton.Right?
                p.Properties.IsRightButtonPressed:p.Properties.IsMiddleButtonPressed))){
                CancelWheel();return;
            }
            if(WheelPending){
                var d=p.Position-w.Start;
                if(d.X*d.X+d.Y*d.Y<36){
                    if(!release)return;
                    CancelWheel();
                    RightTap(w);
                    return;
                }
                WheelPending=false;
                InvalidateVisual();
            }
            int slot=PickSlot(w,p.Position);
            if(slot!=hoverSlot){hoverSlot=slot;InvalidateVisual();}
            if(!release)return;
            string? id=WheelTarget;
            CancelWheel();
            if(id==null)return;
            if(id=="grid"){
                ShowGrid=!ShowGrid;
                session.Notify(ShowGrid?"已显示细分网格  ·  吸附不变":"已隐藏细分网格  ·  保留拍线和小节线，吸附不变");
                return;
            }
            SwitchTool?.Invoke(id);
            if(session.Router.Tool==EditTool.Place)SetBrushPointer(new CanvasPixel(p.Position.X,p.Position.Y));
        }catch(Exception ex){CancelWheel();session.Error(ex);}
    }
    // Do not run the property command as a hit test. It would select,
    // set a cursor and open a card before a right-drag can be recognised.
    void RightTap(ToolGrab w){
        var pt=new CanvasPixel(w.Start.X,w.Start.Y);
        try{w.View.InspectStack(session.Doc.View,pt);return;}
        catch(ChartEditException ex)when(ex.Code=="AMBIGUOUS"){return;}
        catch(ChartEditException ex)when(ex.Code=="MISS"){}
        session.ReleaseAnchor();
        CursorAt(w.View,pt,true,true);
        if(session.Cursor is {} a){
            session.PinPlacement(a);
            session.Notify($"右键锚点 · tick {a.Tick} · X {a.Lane:D2}　粘贴对齐首选键，移动对齐最早时刻和最左轨");
        }
    }
    internal void CancelWheel(){
        if(toolGrab is not {} w)return;
        toolGrab=null;WheelPending=false;hoverSlot=-1;
        if(w.Pointer.Captured==this)w.Pointer.Capture(null);
        InvalidateVisual();
    }
    void PaintWheel(DrawingContext dc){
        if(toolGrab is not {} w)return;
        string tool=session.Router.Tool.ToString().ToLowerInvariant();
        int active=tool=="place"?session.Kind switch{
            Variant.ExUp=>1,Variant.FlickAuto=>2,Variant.Damage=>3,_=>4
        }:Array.IndexOf(Slots,tool);
        if(NativeWheel){
            if(tool=="place")active=session.Kind switch{Variant.Tap=>4,Variant.AirUC=>5,_=>active};
            else if(tool=="width")active=-1;
        }
        WheelPaint.Draw(dc,w.Center,w.Radius,hoverSlot,active,ShowGrid,NativeWheel);
    }
}
