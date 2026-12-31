using Avalonia;
using Avalonia.Media;
using System.Globalization;
namespace AStudio;

internal sealed partial class DesktopWindow {
    // Both pointer gestures and the inspector track an exact node or a
    // beat snapped on one selected curve.
    sealed record SkySpot109(InkPath Path,long Tick,int Index,int End){
        internal bool Node=>Index>=0;
        internal bool ContainsHit=>Array.BinarySearch(SkyChange109.Hits(Path),Tick)>=0;
    }
    sealed record SkyButton109(string Id,string Text,Rect Bounds,bool Enabled,bool Active=false);
    sealed record SkyMenu109(SkySpot109 Spot,Point Anchor,RevisionKey Revision,int Serial,SightPlane Plane,
        Rect Area,SkyButton109[] Buttons,string Title,bool Batch,int Divisions,bool All,long[] Preview);
    SkyMenu109? skyMenu109;
    int skyHover109=-1;
    bool inserting109;
    static readonly IBrush SkyBack109=Brush("#FC101F2E"),SkyBtn109=Brush("#243C50"),
        SkyHover109=Brush("#34607A"),SkyOff109=Brush("#7790A2"),SkyDim109=Brush("#1A2D40"),
        SkyAccent109=Brush("#73EDD8"),SkySoft109=Brush("#C4D5E8"),SkyDrop109=Brush("#FFAAA7");
    static readonly Pen SkyEdge109=new(Brush("#567890"),1);
    static readonly Pen SkyPin109=new(Brush("#FFDB88"),1.5);
    void HideSky109(){
        HideWidth110();
        if(skyMenu109==null)return;
        skyMenu109=null;skyHover109=-1;road.InvalidateVisual();
    }
    bool LiveSky109(SkyMenu109 panel)=>CanEditRoad&&road.Air&&book.Error==null&&roadTool=="select"&&
        trail==null&&sliceTick==null&&session.Doc.View.Key==panel.Revision&&book.Serial==panel.Serial&&
        panel.Plane==road.Plane&&road.Marked.Count==1&&road.Marked.Contains(panel.Spot.Path.Id);
    static SkySpot109 Spot109(InkPath v,long tick,int preferred=-1){
        int at=CornerR5.End(v.Nodes,tick);
        if(preferred>=0&&preferred<v.Nodes.Length&&v.Nodes[preferred].Tick==tick)at=preferred;
        else if(at>0&&v.Nodes[at].Tick!=tick&&v.Nodes[at-1].Tick==tick)at--;
        return new(v,tick,at<v.Nodes.Length&&v.Nodes[at].Tick==tick?at:-1,
            Math.Min(Math.Max(1,at),v.Nodes.Length-1));
    }
    SkySpot109? LocateSky109(SightPlane p,Point at,bool slideOnly){
        if(!CanEditRoad||!road.Air||roadTool!="select"||trail!=null||sliceTick!=null||book.Error!=null||p!=road.Plane)return null;
        var pick=PickRoad(p,at,false);
        if(pick.Grip is {} pin){
            var path=pin.Shape;
            if(path.Pen is not ("line" or "crush" or "airhold")||slideOnly&&path.Pen=="airhold")return null;
            return Spot109(path,pin.ActionTick??path.Nodes[pin.Node].Tick,pin.Node);
        }
        if(pick.Body is not {Pen:"line" or "crush" or "airhold"} owner||slideOnly&&owner.Pen=="airhold"||
           !ContactR5(owner,p,at,false,out var exact,out var end,out _))return null;
        if(end>0&&owner.Nodes[end-1].Tick==owner.Nodes[end].Tick)
            return Spot109(owner,owner.Nodes[end].Tick,end);
        long tick=Math.Clamp(road.Data!.Grid.Snap(exact,session.Divisions),owner.First,owner.Last);
        return tick<p.Start||tick>p.Far?null:Spot109(owner,tick);
    }
    bool EditSection109(SkySpot109 spot){
        var path=spot.Path;
        if(path.Pen is not ("line" or "crush"))return false;
        bool insert=!spot.Node;
        if(insert&&!SkyChange109.Between(path,spot.End,spot.Tick))return false;
        EndPath();SelectPath(path);
        sliceTick=spot.Tick;
        inserting109=insert;
        sliceEdit=new Grip(path,insert?spot.End:spot.Index,0);
        RefreshRoad();
        return true;
    }
    // Prefer the nearest free side of the only stroke under edit. This
    // runs once per menu change, never in the playback rendering loop.
    static Rect MenuArea109(SightPlane plane,InkPath path,Point anchor,double width,double height,Point? cursor=null){
        Rect best=default;
        double lowest=double.PositiveInfinity;
        var boxes=new List<Rect>();
        if(path.Nodes.Length==1)boxes.Add(PreviewSurface.InkBox(plane,path.Pen,path.Nodes[0]));
        else{
            double a=Math.Max(plane.Start,path.First),b=Math.Min(plane.Far,path.Last);
            if(a<=b)for(int k=0;k<=24;k++){
                long t=Math.Clamp((long)Math.Round(a+(b-a)*k/24),path.First,path.Last);
                boxes.Add(PreviewSurface.ActionBox(plane,path,t).Inflate(9));
            }
        }
        void Offer(double left,double top){
            Rect area=new(Math.Clamp(left,6,plane.Width-width-6),Math.Clamp(top,5,plane.Height-height-5),width,height);
            var d=area.Center-(cursor??anchor);
            double score=d.X*d.X+d.Y*d.Y;
            if(area.Inflate(15).Contains(anchor))score+=5e9;
            foreach(var rect in boxes)if(rect.Intersects(area))score+=2e6;
            if(score<lowest){lowest=score;best=area;}
        }
        // Try nearby positions first, scoring them against the current
        // stroke. The caller still gets a centre to click for cancellation.
        if(cursor is {} aim){
            for(int x=-3;x<=3;x++)for(int y=-3;y<=3;y++)
                Offer(aim.X+width*(x*.2-.5),aim.Y+height*(y*.2-.5));
        }
        foreach(int side in new[]{1,-1}){
            foreach(double pad in new[]{24d,58d,94d,150d,214d}){
                Offer(anchor.X+(side>0?pad:-width-pad),anchor.Y-height*.5);
                Offer(anchor.X-width*.5,anchor.Y+(side>0?pad:-height-pad));
            }
            Offer(side>0?plane.Width-width:0,anchor.Y-height*.5);
        }
        return best;
    }
    void ShowSky109(SkySpot109 spot,Point anchor,bool batch=false,int divisions=0,bool all=false){
        var path=spot.Path;
        var plane=road.Plane;
        double width=Math.Min(292,plane.Width-12);
        int rows=batch?3:path.Pen=="line"?4:path.Pen=="airhold"?2:1;
        double rowPitch=Math.Min(34,(plane.Height-49d)/rows);
        double h=39+rows*rowPitch;
        bool canResize=!batch&&path.Pen!="line"&&(spot.Node||path.Pen=="airhold");
        bool footer=canResize&&h+WidthFooter110+10<=plane.Height;
        var fit=MenuArea109(plane,path,anchor,width,h+(footer?WidthFooter110:0));
        var area=new Rect(fit.X,fit.Y,width,h);
        var controls=new List<SkyButton109>();
        void Cell(int row,int column,int columns,string id,string caption,bool enabled=true,bool active=false){
            double pitch=(width-12)/columns;
            controls.Add(new(id,caption,new Rect(area.Left+8+column*pitch,area.Top+33+row*rowPitch,pitch-4,rowPitch-5),enabled,active));
        }
        string title=PenName(path.Pen)+"    "+spot.Tick+" t";
        var nodes=path.Nodes;int i=spot.End;
        long[] preview=[];
        if(batch){
            if(divisions<=0)divisions=Math.Max(1,session.Divisions);
            bool one=nodes.Length==2;
            if(one)all=true;
            long start=all?path.First:nodes[i-1].Tick,end=all?path.Last:nodes[i].Tick;
            string confirm;
            try{
                preview=SkyChange109.Fill(path,road.Data!,divisions,start,end);
                confirm=preview.Length==0?"无空拍":"补 "+preview.Length+" 个";
            }catch(InvalidOperationException){confirm="数量超限";}
            title="补 Action    "+start+" – "+end+" t";
            Cell(0,0,2,"segment","本段",!one,!all);Cell(0,1,2,"all","整条",true,all);
            Cell(1,0,3,"less","−",divisions>1);
            Cell(1,1,3,"reset",divisions+" 格/拍");
            Cell(1,2,3,"more","+",divisions<GridDensity.EveryTick);
            Cell(2,0,2,"back","返回");Cell(2,1,2,"apply",confirm,preview.Length!=0,preview.Length!=0);
        }else{
            if(path.Pen=="line"){
                title+=$"   第 {i} 段";
                int current=PenCurve.AirKind(nodes[i]);
                for(int k=0;k<PenCurve.AirNames.Length;k++)
                    Cell(k/4,k%4,4,"curve"+k,PenCurve.AirNames[k],true,current==k);
                Cell(2,0,3,"point",spot.Node?"改 X / Z":"插入节点");
                Cell(2,1,3,"drop","移除节点",SkyChange109.CanDrop(path,spot.Index));
                Cell(2,2,3,"extend","续画");
                bool toHold=SkyChange109.CanHold(path);
                Cell(3,0,toHold?3:2,"toggle",spot.ContainsHit?"删 Action":"加 Action",spot.Tick>path.First);
                Cell(3,1,toHold?3:2,"batch","补 Action");
                if(toHold)Cell(3,2,3,"switch","转 Hold");
            }else if(path.Pen=="airhold"){
                Cell(0,0,2,"toggle",spot.ContainsHit?"删 Action":"加 Action",spot.Tick>path.First);
                Cell(0,1,2,"batch","补 Action");
                Cell(1,0,1,"switch","转 Air Slide");
            }else{
                Cell(0,0,3,"point",spot.Node?"改 X / Z":"定高插点");
                Cell(0,1,3,spot.Node?"drop":"split",spot.Node?"移除节点":"沿线插点",
                    spot.Node?SkyChange109.CanDrop(path,spot.Index):SkyChange109.Between(path,i,spot.Tick));
                Cell(0,2,3,"extend","续画");
            }
        }
        controls.Add(new("close","×",new Rect(area.Right-30,area.Y+3,26,26),true));
        if(footer)AppendWidth110(path,Math.Max(0,spot.Index),area);
        else if(canResize){
            title=PenName(path.Pen);
            controls.Add(new("width","键宽",new Rect(area.Right-87,area.Y+4,52,24),true));
        }
        skyMenu109=new(spot,anchor,session.Doc.View.Key,book.Serial,plane,area,controls.ToArray(),title,batch,divisions,all,preview);
        skyHover109=-1;road.InvalidateVisual();
    }

    void ExtendOnceR7(InkPath v){
        if(!CanEditRoad||!book.Contains(v.Id)||v.Pen is not ("line" or "slide" or "crush"))return;
        if(v.Pen=="crush"&&VaryingPlane108(v))crushPlane109=true;
        ChangeRoadTool(v.Pen);
        trail=SkyChange109.Explicit(v);
        road.Data!.DraftEnd=Math.Min(DeskMotion.Limit,trail.Last+3840d);
        RefreshRoad();
    }

    // Keep continuous sampling for playback and legacy curves. Only a new
    // inserted key needs a representable left edge. Never clamp a sampled
    // height or a signed centre to the default rails while editing a wider grid.
    PenNode SplitPoint813(SkySpot109 spot){
        var path=spot.Path;int i=spot.End;
        var middle=SkyChange109.Middle(path,i,spot.Tick);
        if(Center813.Review(middle,true)==null||Center813.Review(path.Nodes[i-1],true)!=null||
            Center813.Review(path.Nodes[i],true)!=null)return middle;
        if(path.Pen=="line")return MargreteCurve.HitPoint813(path,spot.Tick);
        var raw=AirSite110.On(path,spot.Tick);
        double center=raw.Left!.Value+raw.Width!.Value*.5;
        double z=Math.Round(raw.Z!.Value,6);
        var (lo,hi)=SkyAxis108.Centres(road.GridLeft108,road.GridRight108,middle.Width);
        if(hi<lo||center<lo-1e-8||center>hi+1e-8)return middle;
        double left=Math.Floor(center-middle.Width*.5+.5+1e-9);
        return middle.WithLaneR6(left,middle.Width) with{Z=z==8?null:z};
    }
    void ApplySky109(SkyMenu109 menu,string id)=>ApplySky109(menu.Spot,menu.Anchor,id,menu);
    void ApplySky109(SkySpot109 spot,Point anchor,string id,SkyMenu109? panel=null){
        var v=spot.Path;var time=spot.Tick;int i=spot.End;
        if(id is "toggle" or "batch" or "apply"&&!IsActionOwnerR3(v)){RoadReport(SelectForActionR3,true);return;}
        InkPath changed;
        switch(id){
            case "width":StandalonePath110(v,Math.Max(0,spot.Index),anchor);return;
            case "point":EditSection109(spot);return;
            case "drop":changed=SkyChange109.Drop(v,spot.Index);break;
            case "split":changed=SkyChange109.Insert(v,i,SplitPoint813(spot));break;
            case "toggle":changed=SkyChange109.Toggle(v,time);break;
            case "switch":changed=SkyChange109.Switch(v,roadWidth);break;
            case "extend":ExtendOnceR7(v);return;
            case "batch":ShowSky109(spot,anchor,true);return;
            case "back":OpenSegment110(v,i-1,anchor.X,spot.Index,spot.Tick);return;
            case "all":case "segment":ShowSky109(spot,anchor,true,panel!.Divisions,id=="all");return;
            case "reset":ShowSky109(spot,anchor,true,session.Divisions,panel!.All);return;
            case "more":case "less":
                var number=AdjacentDensity(panel!.Divisions.ToString(CultureInfo.InvariantCulture),id=="more");
                if(GridDensity.TryNumber(number,out _,out int next))
                    ShowSky109(spot,anchor,true,next,panel!.All);
                return;
            case "apply":
                if(panel==null||!panel.Batch||panel.Preview.Length==0)return;
                changed=v.WithHits81(SkyChange109.Hits(v).Concat(panel.Preview).Order().ToArray());break;
            case "curve0":case "curve1":case "curve2":case "curve3":
            case "curve4":case "curve5":case "curve6":case "curve7":
                changed=SkyChange109.Bend(v,i,id[^1]-'0');break;
            default:return;
        }
        if(ReferenceEquals(v,changed))return;
        changed.Validate();
        if(id=="toggle"&&!spot.ContainsHit&&Center813.Review(changed.ActionPoint(time),true) is {} hitIssue){
            RoadReport("Action · "+hitIssue,true);return;
        }
        if(id=="apply"&&panel!=null)foreach(long t in panel.Preview){
            if(Center813.Review(changed.ActionPoint(t),true) is not {} error)continue;
            RoadReport($"Action · {t} t · {error}",true);return;
        }
        if((road.Grid91.Change(v,changed)??Center813.PathChange(v,changed)) is {} issue){RoadReport(issue,true);return;}
        PathSave("edit",[changed],[]);
        if(id=="toggle"&&!spot.ContainsHit)SelectAction(changed,time);
        else SelectPath(changed);
    }

    bool SkyClick109(Point at,bool left){
        if(skyMenu109 is not {} menu)return false;
        HideSky109();
        if(!left||!LiveSky109(menu))return false;
        foreach(var cell in menu.Buttons){
            if(cell.Bounds.Contains(at)){
                if(cell.Enabled)ApplySky109(menu,cell.Id);
                break;
            }
        }
        return true;
    }
    bool SkyHoverAt109(Point at){
        if(skyMenu109 is not {} panel)return false;
        if(!LiveSky109(panel)){HideSky109();return false;}
        int n=Array.FindIndex(panel.Buttons,b=>b.Bounds.Contains(at)&&b.Enabled);
        if(n!=skyHover109){skyHover109=n;road.InvalidateVisual();}
        return true;
    }
    bool PaintSkyMenu109(DrawingContext g){
        if(skyMenu109 is not {} menu||!LiveSky109(menu))return false;
        var p=menu.Plane;var v=menu.Spot.Path;
        // Mark the actual snapped location, which need not be under the cursor.
        if(menu.Spot.Tick>=p.Start&&menu.Spot.Tick<=p.Far){
            static Point Bottom109(Rect r)=>new(r.Center.X,r.Bottom);
            PenNode? point=menu.Spot.Node?v.Nodes[menu.Spot.Index]:
                v.Pen=="crush"&&SkyChange109.Between(v,menu.Spot.End,menu.Spot.Tick)?SplitPoint813(menu.Spot):null;
            var pt=point is {} site?p.Project(menu.Spot.Tick,site.AxisX,site.HeightZ):
                Bottom109(PreviewSurface.ActionBox(p,v,menu.Spot.Tick));
            g.DrawEllipse(Ink,SkyPin109,pt,5,5);
        }
        if(skyHover109>=0&&menu.Buttons[skyHover109] is {Active:false,Enabled:true,Id:var hovered})
            PreviewBend110(g,menu,hovered);
        if(menu.Batch){
            using var dim=g.PushOpacity(.68);
            foreach(long t in menu.Preview)if(t>=p.Start&&t<=p.Far)PreviewSurface.PaintAction(g,p,v,t,false);
        }
        var area=menu.Area;
        g.DrawRectangle(SkyBack109,SkyEdge109,area,8,8);
        var title=road.PanelText(menu.Title,12,SkySoft109,BarFace110);
        using(g.PushClip(new Rect(area.X+9,area.Y+2,area.Width-40,29)))
            title.Draw(g,new Point(area.Left+11,area.Top+16-title.Height*.5));
        for(int j=0;j<menu.Buttons.Length;j++){
            var cell=menu.Buttons[j];var r=cell.Bounds;
            var back=cell.Active?SkyAccent109:!cell.Enabled?SkyDim109:skyHover109==j?SkyHover109:SkyBtn109;
            if(cell.Id!="close"||skyHover109==j)g.DrawRectangle(back,null,r,5,5);
            var tint=cell.Active?Ink:!cell.Enabled?SkyOff109:cell.Id=="drop"||cell.Id=="toggle"&&menu.Spot.ContainsHit?SkyDrop109:Text;
            var label=road.PanelText(cell.Text,cell.Id=="close"?17:13,tint,BarFace110);
            label.Draw(g,new Point(r.Center.X-label.Width*.5,r.Center.Y-label.Height*.5));
        }
        return true;
    }
}
