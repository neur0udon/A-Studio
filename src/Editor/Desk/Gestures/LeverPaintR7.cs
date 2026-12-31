using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Input;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // Only a live mouse gesture in this window may move the cursor. A touch,
    // pen or memory-host gesture can always use the same stationary ring.
    static class WheelMouse {
        [DllImport("user32.dll")]internal static extern nint GetForegroundWindow();
        [DllImport("user32.dll")]internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]internal static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")]internal static extern bool GetCursorPos(out ScreenPoint point);
        [StructLayout(LayoutKind.Sequential)]
        internal struct ScreenPoint { internal int X,Y; }
    }
    bool MatchesWheelMouse(RoadGrab grab,Point p){
        var at=road.PointToScreen(p);
        return WheelMouse.GetCursorPos(out var pos)&&Math.Abs(at.X-pos.X)<=10*grab.Scaling&&
            Math.Abs(at.Y-pos.Y)<=10*grab.Scaling;
    }
    bool CenterWheelMouse(RoadGrab grab){
        if(!OperatingSystem.IsWindows()||!IsActive||modal||closed||grab.Pointer.Type!=PointerType.Mouse||
           grab.Pointer.Captured!=road||grab.Scaling!=RenderScaling||
           this.TryGetPlatformHandle() is not {HandleDescriptor:"HWND"} native||native.Handle==0||
           WheelMouse.GetForegroundWindow()!=native.Handle)return false;
        // PointToScreen already applies the window's DPI and desktop offset.
        // Avoid warping a rapidly moving pointer on a delayed timer tick.
        if(!MatchesWheelMouse(grab,wheelCursorR7))return false;
        var to=road.PointToScreen(grab.Hub);
        int virtualKey=grab.Button==MouseButton.Right?2:4;
        return WheelMouse.GetAsyncKeyState(virtualKey)<0&&WheelMouse.SetCursorPos(to.X,to.Y)&&
            MatchesWheelMouse(grab,grab.Hub);
    }
}
