using Avalonia;
using Avalonia.Media;

namespace AStudio;

// Each segment keeps its own incoming curve on the destination vertex.
// Time stays linear. A zero code is the legacy straight segment.
internal static partial class PenCurve {
    internal static readonly string[] Names=["S","Si","So","B"];
    internal static readonly string[] AirNames=[..Names,"SiSo","SiSi","SoSo","SoSi"];
    internal static string[] NamesFor(string pen)=>CornerR5.Spatial(pen)?AirNames:Names;

    // Legacy Air Slide vertices carried a width and eased both coordinates
    // with one function. Keep their geometry and original bytes intact.
    internal static int AirKind(PenNode n)=>n.Width>0?n.Curve switch{1=>5,2=>6,_=>n.Curve}:n.Curve;
    internal static PenNode AirBend(PenNode n,int code)=>AirKind(n)==code?n:n.Width==0?n with{Curve=code}:
        PenNode.Line(n.Tick,n.AxisX,n.HeightZ,code);
    // Crush has a real width. Interpret the legacy width marker only on Air Slide.
    internal static int Kind(string pen,PenNode n)=>pen=="line"?AirKind(n):n.Curve;
    internal static PenNode Bend(string pen,PenNode n,int code)=>pen=="line"?AirBend(n,code):n with{Curve=code};
    internal static (double X,double Z) Axes(PenNode end,double progress)=>Sample(AirKind(end),progress);
    internal static (double X,double Z) Sample(int kind,double progress){
        double x=Weight(kind,progress);
        return (x,kind switch{
            1 or 2=>Weight(0,progress),4=>Weight(2,progress),7=>Weight(1,progress),_=>x
        });
    }
    internal static double Weight(int k,double progress){
        double t=Math.Clamp(progress,0,1);
        if(t==0||t==1)return t;
        return k switch{
            1 or 4 or 5=>Math.Sin(t*Math.PI*.5),
            2 or 6 or 7=>1-Math.Cos(t*Math.PI*.5),
            3=>t*t*(3-2*t),
            >=8 and <=33=>RpeEase813.Value(k-4,t),
            _=>t
        };
    }
}

internal sealed partial class DesktopWindow {
    int groundCurve,airCurve,crushCurve;
    int lastSky81=1;
    bool lastDamage81;
    // Direction is local to one use of a pen. Retain the native-vs-explicit
    // Up flag in the existing preferences format, but never a left/right aim.
    BrushState81 Brush81=>new(airCurve,groundCurve,crushCurve,nodeFlagsR7,lastSky81,
        explicitUp?1:-1,1,crushPlane109,lastDamage81);
    void RestoreBrush81(BrushState81 state){
        (airCurve,groundCurve,crushCurve,nodeFlagsR7,lastSky81,_,_,crushPlane109,lastDamage81)=state;
        // Legacy RPE-only choices could be saved from the inspector. They
        // have no matching AIR wheel item. Leave the path data untouched.
        if(!AirPreset92(airCurve))airCurve=0;
        if(!AirPreset92(crushCurve))crushCurve=0;
        explicitUp=state.Up>=0;
        upDirection=downDirection=1;
    }
    string? curveNoticeR7;
    static bool AirPreset92(int curve)=>curve is >=0 and <=7;
    void RememberCurveR7(string tool,int curve,bool fromWheel=false){
        if(tool is not ("line" or "slide" or "crush")||!PenCurve.Valid813(tool,curve))return;
        if(tool!="slide"&&(!fromWheel||!AirPreset92(curve)))return;
        if(CurveFor(tool)==curve&&curveNoticeR7==null)return;
        if(tool=="line")airCurve=curve;
        else if(tool=="crush")crushCurve=curve;
        else groundCurve=curve;
        // ApplySector writes the entire wheel state once, including the tool.
        if(!fromWheel)SaveBrushR7();
    }
    void SaveBrushR7(){
        try{
            prefs.SaveCurvesR7(Brush81);curveNoticeR7=null;
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException){
            curveNoticeR7="笔刷偏好未能写入，本次仍会记住选择。";
            RoadReport(curveNoticeR7,true);
        }
    }
    int CurveFor(string pen)=>pen switch{"slide"=>groundCurve,"line"=>airCurve,"crush"=>crushCurve,_=>0};
}
