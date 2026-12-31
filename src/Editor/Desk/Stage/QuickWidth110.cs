using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using System.Globalization;

namespace AStudio;

internal sealed partial class PreviewSurface {
    // Substitution at paint time only. Chart, playback indices and undo history
    // still describe the committed state throughout a drag.
    internal (int Index,Shape Shape)? WidthNote110;
    internal InkPath? WidthPath110;
    InkPath Display110(InkPath path)=>WidthPath110 is {} current&&current.Id==path.Id?current:path;
}

internal sealed partial class DesktopWindow {
    const double WidthFooter110=60;
    const string WidthDrag110="width-slider";
    sealed record WidthMenu110(RevisionKey Key,int Serial,SightPlane Plane,Rect Area,
        int Index,InkPath? Path,int Node,int Original,string Caption,bool Footer){
        internal double Left=>Area.Left+(Footer?58:22);
        internal double Right=>Area.Right-22;
        internal double Axis=>Area.Top+(Footer?22:47);
        internal double Stop(int width)=>Left+(Right-Left)*(width-1)/15;
        internal int Snap(double x)=>1+(int)Math.Round(Math.Clamp((x-Left)/(Right-Left),0,1)*15,MidpointRounding.AwayFromZero);
        internal Rect Track=>new Rect(Left-15,Axis-17,Right-Left+30,Area.Bottom-Axis+13);
        internal Rect Close=>new Rect(Area.Right-31,Area.Top+2,27,26);
    }
    WidthMenu110? widthMenu110;
    int widthNow110;
    bool widthHot110,closeHot110;
    double widthOffset110;

    void HideWidth110(){
        if(widthMenu110==null)return;
        widthMenu110=null;
        widthHot110=closeHot110=false;
        widthOffset110=0;
        road.WidthNote110=null;
        road.WidthPath110=null;
        ResizeCursor(false);
        road.InvalidateVisual();
    }

    bool WidthLive110(WidthMenu110 panel){
        bool resizing=roadGrab?.Tool==WidthDrag110&&CanPreviewRoad;
        if((!CanEditRoad&&!resizing)||book.Error!=null||panel.Key!=session.Doc.View.Key||
           (resizing?panel.Plane with{Start=road.Plane.Start,Range=road.Plane.Range}:panel.Plane)!=road.Plane||
           panel.Serial!=book.Serial||trail!=null||sliceTick!=null||fillStart108!=null)return false;
        var selected=StageRouter.Control.Selection;
        if(panel.Path is {} path)
            return (!path.Sky||road.Air)&&selected.Length==0&&road.Marked.Count==1&&road.Marked.Contains(path.Id);
        return selected is [var active]&&panel.Index==active&&road.Marked.Count==0&&
            session.Doc.View.Items[active].Reference?.Short is {} shape&&(shape.Kind!=Variant.AirUC||road.Air);
    }

    void SetPanel110(Rect area,int row,InkPath? path,int node,int width,string caption,bool footer){
        HideWidth110();
        widthNow110=width;
        widthMenu110=new(session.Doc.View.Key,book.Serial,road.Plane,area,row,path,node,width,caption,footer);
        road.InvalidateVisual();
    }

    static Rect CardArea110(SightPlane p,Point at,Rect box){
        double w=Math.Min(300,p.Width-12),h=89;
        double x=Math.Clamp(at.X-w*.5,6,p.Width-w-6);
        double y=box.Top>=h+17?box.Top-h-10:box.Bottom+10;
        return new(x,Math.Clamp(y,5,p.Height-h-5),w,h);
    }
    static string NoteName110(Shape shape)=>shape.Kind switch{
        Variant.Tap=>"Tap",Variant.AirUC=>"Air Up",Variant.Damage=>"Damage",
        Variant.Flick or Variant.FlickAuto or Variant.FlickLeft or Variant.FlickRight=>"Flick",_=>"EX Tap"
    };
    static string LineName110(InkPath path,int i){
        string name=path.Pen switch{"hold"=>"Hold","slide"=>"Slide",_=>PenName(path.Pen)};
        if(path.Ex)name="EX "+name;
        return path.Pen is "slide" or "line" or "crush"&&path.Nodes.Length>1?name+" · 节点 "+(i+1):name;
    }
    void StandalonePath110(InkPath path,int i,Point at){
        if(path.Pen=="line"||(uint)i>=path.Nodes.Length)return;
        SelectPath(path);
        var node=path.Nodes[i];
        var p=road.Plane;
        var box=PreviewSurface.InkBox(p,path.Pen,node);
        if(!box.Inflate(10).Contains(at))box=new Rect(at.X-1,at.Y-6,2,12);
        SetPanel110(CardArea110(p,at,box),-1,path,i,node.Width,LineName110(path,i),false);
    }
    void AppendWidth110(InkPath path,int i,Rect area){
        if(path.Pen=="line")return;
        SetPanel110(new(area.X,area.Bottom,area.Width,WidthFooter110),-1,path,i,path.Nodes[i].Width,"",true);
    }
    // Ground keys follow their left edge. Bound AIR keys keep the line fixed.
    InkPath SetWidth110(InkPath path,int index,int width){
        var nodes=path.Nodes.ToArray();
        var n=nodes[index];
        if(road.Grid91.X(n.AxisX,width) is {} issue)throw new InvalidDataException(issue);
        var next=n.ResizeRail81(width,true);
        nodes[index]=next;
        if(path.Pen is "hold" or "airhold"){
            nodes[1-index]=nodes[1-index] with{X=next.X,CenterX=next.CenterX,Width=width};
        }
        var shape=path with{Nodes=nodes};
        shape.Validate();
        return shape;
    }

    static Request SetShort110(Shape a,int x,int width,long tick)=>
        new(EditKind.Width,Ticks:tick-a.Tick,Lanes:x-a.X,Width:width){ExactSite110=true};

    void UpdateWidth110(Point at,bool release){
        if(widthMenu110 is not {} panel||!WidthLive110(panel)){
            DropRoadGrab();return;
        }
        int width=panel.Snap(at.X-widthOffset110);
        Request? command=null;
        string? error=null;
        if(width!=panel.Original){
            if(panel.Path is {} path){
                if(widthNow110!=width||road.WidthPath110==null){
                    try{road.WidthPath110=SetWidth110(path,panel.Node,width);}
                    catch(InvalidDataException ex){error=ex.Message;}
                }
            }else{
                var shape=session.Doc.View.Items[panel.Index].Reference!.Short;
                int left=Math.Min(shape.X,16-width);
                command=SetShort110(shape,left,width,shape.Tick);
                if(widthNow110!=width||release){
                    var allowed=StageRouter.Control.Can(panel.Key,command);
                    if(!allowed.Enabled)error=allowed.Reason;
                }
                if(error==null&&road.Data is {} data)
                    error=road.Grid91.X(data.PreviewLaneR6(panel.Index,left,width)+width*.5,width);
                if(error==null)road.WidthNote110=(panel.Index,shape with{X=left,Width=width});
            }
        }else{
            road.WidthNote110=null;road.WidthPath110=null;
        }
        if(error!=null){
            DropRoadGrab();RoadReport(error,true);return;
        }
        if(widthNow110!=width){widthNow110=width;road.InvalidateVisual();}
        if(!release)return;
        var change=road.WidthPath110;
        DropRoadGrab();
        if(width==panel.Original)return;
        if(change!=null){PathSave("edit",[change],[]);SelectPath(change);}
        else if(command!=null)StageCommit(command,panel.Key);
    }

    bool WidthPress110(PointerPressedEventArgs e,Point at,bool left){
        if(widthMenu110 is not {} panel)return false;
        if(!WidthLive110(panel)){CloseArrowMenu();return left;}
        if(!left){CloseArrowMenu();return false;}
        if(!panel.Area.Contains(at)){
            if(panel.Footer)return false;
            CloseArrowMenu();return true;
        }
        if(!panel.Footer&&panel.Close.Contains(at)){CloseArrowMenu();return true;}
        if(!panel.Track.Contains(at))return true;
        var delta=at.X-panel.Stop(widthNow110);
        widthOffset110=Math.Abs(at.Y-panel.Axis)<13&&Math.Abs(delta)<=Math.Min(12,(panel.Right-panel.Left)/30)?delta:0;
        roadGrab=new(e.Pointer,MouseButton.Left,e.Timestamp,panel.Key,panel.Plane,at,default,0,false,WidthDrag110,null,RenderScaling);
        dragSerialR2=book.Serial;
        e.Pointer.Capture(road);
        if(e.Pointer.Captured!=road){DropRoadGrab();return true;}
        widthHot110=true;ResizeCursor(true);UpdateWidth110(at,false);road.InvalidateVisual();
        return true;
    }
    bool WidthHover110(Point at){
        if(widthMenu110 is not {} panel)return false;
        if(!WidthLive110(panel)){CloseArrowMenu();return false;}
        bool hot=panel.Track.Contains(at),close=!panel.Footer&&panel.Close.Contains(at);
        if(hot!=widthHot110||close!=closeHot110){
            widthHot110=hot;closeHot110=close;
            ResizeCursor(hot);road.InvalidateVisual();
        }
        if(panel.Footer&&panel.Area.Contains(at)&&skyHover109>=0){
            skyHover109=-1;road.InvalidateVisual();
        }
        return !panel.Footer||panel.Area.Contains(at);
    }
    static readonly Pen WidthEmpty110=new(Brush("#34607A"),4,lineCap:PenLineCap.Round);
    static readonly Pen WidthFull110=new(Brush("#73EDD8"),4,lineCap:PenLineCap.Round);
    static readonly Pen WidthMinor110=new(Brush("#7790A2"),1);
    static readonly Pen WidthOn110=new(Brush("#73EDD8"),1);
    void PaintWidth110(DrawingContext g){
        if(widthMenu110 is not {} panel||!WidthLive110(panel))return;
        var box=panel.Area;
        double cy=panel.Axis;
        g.DrawRectangle(SkyBack109,SkyEdge109,box,7,7);
        void Label(string value,double x,double y,IBrush ink,double size=13,bool heavy=false){
            var face=heavy?new Typeface(EditorFonts.Family,FontStyle.Normal,FontWeight.Bold):BarFace110;
            var text=road.PanelText(value,size,ink,face);
            text.Draw(g,new Point(x-text.Width*.5,y-text.Height*.5));
        }
        Label("键宽",box.Left+26,panel.Footer?cy:box.Top+16,Text,13,true);
        if(!panel.Footer){
            Label(panel.Caption,box.Center.X,box.Top+16,SkySoft109,12);
            var close=panel.Close;
            if(closeHot110)g.DrawRectangle(SkyHover109,null,close,4,4);
            Label("×",close.Center.X,close.Center.Y-1,closeHot110?Text:SkySoft109,19);
        }
        double head=panel.Stop(widthNow110);
        g.DrawLine(WidthEmpty110,new Point(panel.Left,cy),new Point(panel.Right,cy));
        if(widthNow110>1)g.DrawLine(WidthFull110,new Point(panel.Left,cy),new Point(head,cy));
        for(int k=1;k<=16;k++){
            double x=panel.Stop(k);
            bool major=k==1||k%4==0;
            g.DrawLine(k<=widthNow110?WidthOn110:WidthMinor110,new Point(x,cy+7),new Point(x,cy+(major?13:10)));
            if(major)Label(k.ToString(CultureInfo.InvariantCulture),x,cy+23,k==widthNow110?SkyAccent109:SkySoft109,11);
        }
        var knob=new Rect(head-13,cy-12,26,24);
        if(widthHot110)g.DrawRectangle(SkyHover109,null,knob.Inflate(2),8,8);
        g.DrawRectangle(SkyAccent109,null,knob,6,6);
        Label(widthNow110.ToString(CultureInfo.InvariantCulture),head,cy-.5,Ink,14,true);
    }
}
