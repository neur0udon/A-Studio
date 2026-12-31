using Avalonia;

namespace AStudio;

internal enum WheelPageR7 { Main, Air, Ground, Line, Crush, Hold, Up, Down, More, Tap }

internal static partial class WheelPaint {
    internal const int MoreR7=8, ModeR7=9, DamageR8=10, NormalTap81=11, NodeStartR7=20, NodeEndR7=21;
    internal const int HoldToolR7=22, HoldCancelR7=-2;
    // IDs are the existing tool/option IDs, in clockwise order, from north.
    // Keep the root's R6 tool directions in sync with the old badge art.
    static readonly int[] RootIds=[0,1,2,3,4,5,6,7], AirIds=[0,1,4,5,3,2],
        GroundIds=[0,1,2,3], LineIds=[0,1,2,3,MoreR7,NodeEndR7],
        CrushIds=[0,1,2,3,ModeR7,MoreR7,NodeEndR7,NodeStartR7],
        MoreIds=[4,5,6,7], UpIds=[0,1,2], DownIds=[2,1,0],
        HoldIds=[HoldToolR7], TapIds=[DamageR8,NormalTap81];

    static int[] Items(WheelPageR7 page)=>page switch{
        WheelPageR7.Main=>RootIds, WheelPageR7.Air=>AirIds, WheelPageR7.Ground=>GroundIds,
        WheelPageR7.Line=>LineIds, WheelPageR7.Crush=>CrushIds, WheelPageR7.Hold=>HoldIds,
        WheelPageR7.Up=>UpIds, WheelPageR7.Down=>DownIds, WheelPageR7.More=>MoreIds,
        WheelPageR7.Tap=>TapIds,_=>throw new ArgumentOutOfRangeException(nameof(page))
    };
    // Clockwise along the bottom goes right to left. Reverse the IDs to
    // keep left and right in screen space. The other six spokes cancel.
    static double FanAxis(WheelPageR7 page)=>page==WheelPageR7.Down?Math.PI:0;
    static int Spokes(WheelPageR7 page)=>page is WheelPageR7.Up or WheelPageR7.Down?9:Items(page).Length;
    static double Rotation(WheelPageR7 page)=>page switch{
        WheelPageR7.Up or WheelPageR7.Down=>FanAxis(page)-Math.Tau/9, WheelPageR7.Tap=>-Math.PI*.5, _=>0
    };
    static Rect HoldOption(double radius,bool endpoint){
        double width=Math.Min(112,radius*.98),height=Math.Min(34,radius*.32);
        double y=(endpoint?-1:1)*radius*.67;
        return new Rect(-width/2,y-height/2,width,height);
    }
    internal static WheelPageR7? NextR7(WheelPageR7 page,int key)=>(page,key) switch{
        (WheelPageR7.Main,5)=>WheelPageR7.Tap,
        (WheelPageR7.Main,2)=>WheelPageR7.Air,(WheelPageR7.Main,3)=>WheelPageR7.Ground,
        (WheelPageR7.Air,0)=>WheelPageR7.Up,(WheelPageR7.Air,1)=>WheelPageR7.Line,
        (WheelPageR7.Air,2)=>WheelPageR7.Hold,(WheelPageR7.Air,4)=>WheelPageR7.Crush,
        (WheelPageR7.Air,5)=>WheelPageR7.Down,
        (WheelPageR7.Line or WheelPageR7.Crush,MoreR7)=>WheelPageR7.More,
        _=>null
    };

    internal static (Point Center,double Radius) Fit(Point start,double width,double height)=>
        RingGeometry.Fit(start,width,height);

    internal static int PickR7(WheelPageR7 page,Point hub,Point at,double radius){
        var ids=Items(page);
        int n=RingGeometry.Index(hub,at,radius,Spokes(page),Rotation(page));
        if(n<0||n>=ids.Length)return -1;
        if(page==WheelPageR7.Hold){
            var local=new Point(at.X-hub.X,at.Y-hub.Y);
            if(HoldOption(radius,true).Contains(local))return NodeEndR7;
            if(HoldOption(radius,false).Contains(local))return HoldCancelR7;
        }
        return ids[n];
    }
}
