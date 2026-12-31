using Avalonia;
using Avalonia.Media;
using System.Globalization;

namespace AStudio;

// Directional arrows are authored in the project layer. Never alias an
// unverified physical arrow to the editable UC byte in the binary chart.
internal static class ArrowGlyph {
    static readonly string[] up=["arrow-UL","arrow-UC","arrow-UR"];
    static readonly string[] down=["arrow-DL","arrow-DC","arrow-DR"];
    static readonly string[] sides=["偏左","居中","偏右"];
    internal static bool Valid(string pen)=>pen is "arrow-UL" or "arrow-UC" or "arrow-UR" or
        "arrow-DL" or "arrow-DC" or "arrow-DR";
    internal static bool Rise(string pen)=>pen is "arrow-UL" or "arrow-UC" or "arrow-UR";
    internal static string Code(bool rise,int dir)=>(rise?up:down)[dir];
    internal static int Side(string? pen)=>pen switch {
        "UL" or "DL" or "arrow-UL" or "arrow-DL"=>0,
        "UR" or "DR" or "arrow-UR" or "arrow-DR"=>2,
        _=>1
    };
    internal static string Label(int dir)=>sides[dir];
    internal static string Title(string pen)=>(Rise(pen)?"Up ":"Down ")+Label(Side(pen));

}

internal sealed partial class PreviewSurface {
    internal static Rect ArrowBox(SightPlane p,PenNode n){
        var a=p.Project(n.Tick,n.LaneX,8);
        var b=p.Project(n.Tick,n.LaneX+n.Width,8);
        return p.AirRect(a.X,a.Y,Math.Max(1,b.X-a.X),p.Scale(n.Tick));
    }
    static void PaintArrow(DrawingContext g,SightPlane p,string pen,PenNode n,bool picked,double? seconds,bool inverted,bool joined=false){
        if(p.Passed(n.Tick)||n.Tick>p.Far||!AirDiagonal.Project(p,pen,n,out var diagonal))return;
        diagonal=diagonal with{Inverted=inverted};
        if(p.InPlayback)AirFlow108.Projected(p,diagonal,seconds).Paint(g);
        else diagonal.Paint(g,picked,seconds);
        if(joined)JoinedArrow109(g,p,diagonal,p.Project(n.Tick,n.AxisX,8),n.Tick);
    }
}

internal sealed partial class DesktopWindow {
    int upDirection=1,downDirection=1;
    bool explicitUp;

    void SetArrow(string id,int dir){
        if((uint)dir>2)throw new ArgumentOutOfRangeException(nameof(dir));
        if(id=="air"){upDirection=dir;explicitUp=true;}
        else if(id=="down")downDirection=dir;
        else throw new ArgumentException("方向只适用于 Up 和 Down。",nameof(id));
    }
    int ArrowFor(string id)=>id=="down"?downDirection:upDirection;
    string ArrowCode(string id)=>ArrowGlyph.Code(id=="air",ArrowFor(id));
    bool UsesArrow(string id)=>id=="down"||id=="air"&&(explicitUp||!session.Doc.View.NativeLayers);
    InkPath? SelectedArrow()=>road.Marked.Count==1&&StageRouter.Control.Selection.Length==0?
        book.Current.FirstOrDefault(v=>road.Marked.Contains(v.Id)&&ArrowGlyph.Valid(v.Pen)):null;

    void PreviewArrow(SightPlane p,string id,Point at){
        var candidate=widthDraft81??GetNode(p,id,at);
        string pen=ArrowCode(id);
        if(Rolling&&pathHover==at&&candidate!=null&&tip==candidate&&proposal?.Pen==pen)return;
        ClearPathGhost();pathHover=at;
        if(candidate is {} node){
            tip=node;
            proposal=new InkPath(Guid.Empty,pen,false,[node]);
            pathBlock=PathConflict(proposal)??road.Grid91.Change(null,proposal);
            road.PlacementInfo=$"{BrushX813(node.AxisX)}  ·  {node.Tick} t";
        }
        road.InvalidateVisual();
    }
    void ArrowGesture(RoadGrab grab,Point at,bool release){
        PreviewArrow(grab.Plane,grab.Tool,at);
        if(!release)return;
        var pending=proposal;
        string? block=pathBlock;
        DropRoadGrab();
        if(block!=null||pending==null){RoadReport(block??"请在空中网格内放置箭头。",true);return;}
        var placed=pending with{Id=Guid.NewGuid()};
        PathSave("edit",[placed],[]);
        SelectPath(placed);
    }
    void TurnArrow(InkPath path,int dir){
        if(path.Pen==ArrowGlyph.Code(ArrowGlyph.Rise(path.Pen),dir))return;
        var changed=path with{Pen=ArrowGlyph.Code(ArrowGlyph.Rise(path.Pen),dir)};
        PathSave("edit",[changed],[]);
        SelectPath(changed);
    }

    void CloseArrowMenu()=>HideSky109();
}
