using Avalonia;
using Avalonia.Media;
using System.Globalization;

namespace AStudio;

// Use the continuous shape of the stroke, including its varying width.
// Inserting an integer-width node here would move the reported left edge.
internal readonly record struct AirSite110(long? Tick,double? Left,double? Width,double? Z){
    internal static AirSite110 Of(PenNode n,bool line=false)=>new(n.Tick,line?n.AxisX:n.LaneX,line?null:n.Width,n.HeightZ);
    internal static AirSite110 Hit(InkPath owner,long time)=>Of(owner.ActionPoint(time));
    internal static AirSite110 On(InkPath v,long time){
        var nodes=v.Nodes;
        if(nodes.Length==0||time<v.First||time>v.Last)throw new InvalidDataException("Action 须在线段以内。");
        int i=CornerR5.End(nodes,time);
        if(nodes[i].Tick==time)return Of(nodes[i],v.Pen=="line");
        if(nodes[i-1].Tick==time)return Of(nodes[i-1],v.Pen=="line");
        var a=nodes[i-1];var b=nodes[i];
        var (t,h)=PenCurve.OnPath813(a,b,PenCurve.Kind(v.Pen,b),CornerR5.Ratio(a,b,time));
        if(v.Pen=="line")return new(time,a.AxisX+(b.AxisX-a.AxisX)*t,null,a.HeightZ+(b.HeightZ-a.HeightZ)*h);
        return new(time,a.LaneX+(b.LaneX-a.LaneX)*t,a.Width+(b.Width-a.Width)*t,
            a.HeightZ+(b.HeightZ-a.HeightZ)*h);
    }
    internal string Cell(int k){
        double? v=k switch{0=>Tick,1=>Left+(Width??0)*.5,2=>Width,_=>Z};
        return v.HasValue?AirUnits110.Number(v.Value):"—";
    }
}

internal sealed partial class DesktopWindow {
    sealed record AirBar110(string Name,AirSite110 Head,AirSite110? Tail=null,AirSite110? Middle=null,
        bool Menu=false,InkPath? Source=null,long? Act=null,int Row=-1,int Index=-1){
        internal int[] Fields=>Act!=null?[0,2]:Source?.Pen switch{
            "line"=>[0,1,3],"crush"=>[0,1,2,3],_=>[0,1,2]};
        internal int Columns=>Middle!=null?3:Tail!=null?2:1;
    }
    sealed record CachedBar110(AirBar110 Bar,RevisionKey Key,int Serial,PendingInput110 State,SightPlane Plane,int Width);
    CachedBar110? cachedBar110;
    static AirBar110 BarFor110(InkPath path,int index=-1,bool menu=false){
        var nodes=path.Nodes;
        // The drawing brush can fill both ends in one pass. An existing
        // single-hit Crush still opens as one point, without a phantom tail.
        bool pair=nodes.Length>1||path.Pen is "line" or "airhold"||path.Pen=="crush"&&!menu&&index<0;
        AirSite110? tail=nodes.Length>1?AirSite110.Of(nodes[^1],path.Pen=="line"):pair?new AirSite110():null;
        AirSite110? middle=index>0&&index<nodes.Length-1?AirSite110.Of(nodes[index],path.Pen=="line"):null;
        var name=ArrowGlyph.Valid(path.Pen)?"Air "+ArrowGlyph.Title(path.Pen):PenName(path.Pen);
        return new(name,AirSite110.Of(nodes[0],path.Pen=="line"),tail,middle,menu,path,Index:index);
    }
    bool ValidBar110(AirBar110 bar){
        if(bar.Act!=null&&bar.Source is {} owner&&!IsActionOwnerR3(owner))return false;
        if(bar.Menu)return FreshBar110()==bar;
        if(cachedBar110 is {} cached&&ReferenceEquals(bar,cached.Bar))
            return cached.Key==session.Doc.View.Key&&cached.Serial==book.Serial&&
                cached.Plane==road.Plane&&cached.Width==roadWidth&&InputCurrent110(cached.State);
        return true;
    }
    // An existing note can stay pinned while a new Air tool seeks a beat.
    // Once a field is being typed, only that field owns the keyboard.
    bool AirBrushAvailableR5=>coords110==null||
        InspectingR5&&IsSky(roadTool)&&!coordCard110.IsKeyboardFocusWithin&&pathGrip==null;
    bool CanBar110=>CanEditRoad&&road.Air&&AirBrushAvailableR5&&!RoadWheel&&fillStart108==null&&book.Error==null;
    void RememberBar110(){
        if(!CanBar110||RoadCaptured||!IsSky(roadTool)&&sliceEdit==null){cachedBar110=null;return;}
        if(FreshBar110() is {Menu:false} bar&&!ReferenceEquals(bar,cachedBar110?.Bar))
            cachedBar110=new(bar,session.Doc.View.Key,book.Serial,new(roadTool,trail,sliceTick,sliceEdit),road.Plane,roadWidth);
    }
    AirBar110? AirBarState110(){
        if(!CanBar110)return null;
        if(FreshBar110() is {} current)return current;
        if(!RoadCaptured&&skyMenu109==null&&widthMenu110==null&&
            cachedBar110 is {} cached&&ValidBar110(cached.Bar))return cached.Bar;
        return null;
    }
    AirBar110? FreshBar110(){
        if(!CanBar110)return null;
        if(skyMenu109 is {} menu){
            if(!LiveSky109(menu)||menu.Batch)return null;
            var spot=menu.Spot;
            var v=road.WidthPath110??spot.Path;
            if(spot.ContainsHit&&!spot.Node)return new("Air Action",AirSite110.Hit(v,spot.Tick),Menu:true,Source:v,Act:spot.Tick);
            return BarFor110(v,spot.Index,true);
        }
        if(widthMenu110 is {} size){
            if(!WidthLive110(size))return null;
            if(size.Path is {} path)return path.Sky?BarFor110(road.WidthPath110??path,size.Node,true):null;
            var data=road.Data!;
            var note=data.Frame.Items[size.Index].Reference!.Short;
            double lane=data.LaneXR6(size.Index);
            if(road.WidthNote110 is {} preview&&preview.Index==size.Index){
                note=preview.Shape;
                lane=road.WidthLaneR6(data,size.Index,note);
            }
            return note.Kind==Variant.AirUC?new("Air Up",new(note.Tick,lane,note.Width,8),Menu:true,Row:size.Index):null;
        }
        if(roadGhost is {Kind:Variant.AirUC,Valid:true} ghost)
            return new("Air Up",new(ghost.Tick,GhostLaneR6(ghost.X,ghost.Width),ghost.Width,8));
        if(actionTip is long t&&(proposal??pathGrip?.Shape) is {} target)
            return new("Air Action",AirSite110.Hit(target,t),Source:target,Act:t);
        // A selected Slide exposes its complete editor on click. A held
        // stroke only shows its geometry, never a second Tab readout.
        if(pathGrip is {Shape.Pen:"line",ActionTick:null})return null;
        if(pathGrip is {Shape.Sky:true} grip){
            var shape=proposal??grip.Shape;
            if(grip.ActionTick is long act){
                long when=act+shape.First-grip.Shape.First;
                return new("Air Action",AirSite110.Hit(shape,when),Source:shape,Act:when);
            }
            return BarFor110(shape,grip.Node);
        }
        if(roadGrab?.Hit is {Node.Elevated:true} hit&&hit.Node.Kind==M11.Kind.Air){
            var n=hit.Node;return new("Air",new((long)n.Tick,road.Data!.LaneXR6(hit.Index),n.Width,n.Height));
        }
        if(!IsSky(roadTool)&&sliceEdit==null)return null;
        if(proposal is {Sky:true} live&&pathBlock==null)return BarFor110(live,sliceEdit?.Node??-1);
        if(brushHover is {Kind:Variant.AirUC,Valid:true} shortNote&&shortNote.Plane==road.Plane)
            return new("Air Up",new(shortNote.Tick,shortNote.X,shortNote.Width,8));
        // Keep the last usable coordinates across the gap between grid
        // and panel. The ghost and the unlocked plane still disappear.
        if(!RoadCaptured&&proposal==null&&tip==null&&beatHint==null&&
            cachedBar110 is {} saved&&ValidBar110(saved.Bar))return saved.Bar;
        if(sliceEdit is {} edit)return BarFor110(edit.Shape,edit.Node);
        if(CandidateBarR3() is {} candidate)return candidate;
        if(trail is {Sky:true} stroke)return BarFor110(stroke);
        return null;
    }
    Rect BarArea110(SightPlane p,AirBar110 bar){
        double w=Math.Min(p.Width-20,bar.Middle!=null?326:bar.Tail!=null?258:192);
        double h=(bar.Tail==null?39:64)+bar.Fields.Length*29+(bar.Act!=null?21:0);
        double y=Math.Max(3,Math.Min(Math.Clamp(p.Horizon*.62,64,100),p.Height-h-5));
        var r=new Rect(14,y,w,h);
        if(InspectingR5&&coordCard110.IsVisible&&coordCard110.TranslatePoint(default,road) is {} at){
            double bottom=at.Y+coordCard110.Bounds.Height+6;
            if(bottom+h<=p.Height-4)return r.WithY(Math.Max(y,bottom));
            // A short window has room for one live row before the horizon.
            // The full editor never moves. Only an unplaced point uses this row.
            double x=at.X+coordCard110.Bounds.Width+10;
            if(p.Horizon<56||x+272>p.Width-10)return default;
            return new Rect(x,p.Horizon-29,272,26);
        }
        bool Covers(Rect box)=>
            widthMenu110 is {} f&&box.Intersects(f.Area)||
            skyMenu109 is {} panel&&box.Intersects(panel.Area);
        if(Covers(r))r=new Rect(p.Width-w-14,y,w,h);
        if(Covers(r))r=new Rect(8,p.Height-h-6,w,h);
        if(Covers(r))r=new Rect(p.Width-w-8,p.Height-h-6,w,h);
        if(Covers(r))return default;
        if(sliceTick!=null){
            var occupied=ActiveSectionR3(p).Inflate(7);
            if(occupied.Intersects(r)){
                var top=r.WithY(3);
                var bottom=r.WithY(p.Height-h-3);
                if(!occupied.Intersects(top))return top;
                if(!occupied.Intersects(bottom))return bottom;
                if(occupied.Left>=190)return r.WithWidth(Math.Min(r.Width,occupied.Left-r.X));
                return default; // all cells stay clickable, Tab still opens the inspector
            }
        }
        return r;
    }
    static Rect BarField110(AirBar110 bar,Rect r,int col,int row){
        double cw=(r.Width-72)/bar.Columns;
        return new(r.X+62+col*cw,r.Y+(bar.Tail==null?32:56)+row*29,cw-5,25);
    }
    bool AirBarPress110(Point at){
        if(AirBarState110() is not {} bar)return false;
        var r=BarArea110(road.Plane,bar);
        if(r.Width==0||!r.Contains(at))return false;
        if(r.Height==26)return LockAirBar110();
        var fields=bar.Fields;
        for(int i=0;i<bar.Columns;i++)for(int j=0;j<fields.Length;j++){
            if(BarField110(bar,r,i,j).Contains(at))return OpenCell110(bar,i,fields[j]);
        }
        return true;
    }
    bool LockAirBar110(){
        if(AirBarState110() is not {} bar)return false;
        int col=bar.Tail?.Tick!=null?bar.Columns-1:0;
        return OpenCell110(bar,col,0);
    }
    static readonly Typeface BarFace110=new(EditorFonts.Family);
    static readonly Typeface BarNumber110=new(EditorFonts.Family,FontStyle.Normal,FontWeight.SemiBold);
    void AirOverlay110(DrawingContext g,SightPlane p){
        RoadOverlay(g,p);
        PaintPointerClock813(g);
        if(AirBarState110() is not {} bar)return;
        var r=BarArea110(p,bar);
        if(r.Width==0)return;
        g.DrawRectangle(SkyBack109,SkyEdge109,r,8,8);
        void Print(string s,double x,double y,IBrush c,bool number=false,double size=13,double room=0){
            var ft=road.PanelText(s,size,c,number?BarNumber110:BarFace110,room);
            ft.Draw(g,new Point(x-(room>0?ft.Width*.5:0),y-ft.Height*.5));
        }
        if(r.Height==26){
            var site=bar.Tail is {Tick:not null} end?end:bar.Head;
            string summary=site.Cell(0)+" tick   中心 X "+site.Cell(1);
            if(site.Width!=null)summary+="   宽 "+site.Cell(2);
            if(site.Z!=null)summary+="   Z "+site.Cell(3);
            Print(summary,r.X+115,r.Center.Y,Text,false,12,211);
            Print("Tab",r.Right-23,r.Center.Y,Mint,true,12,34);
            return;
        }
        Print(bar.Name,r.X+13,r.Y+17,Text,false,14);
        if(!bar.Menu&&StagedAirR3(roadTool)&&sliceEdit==null&&!NoteDragR2){
            string phase=sliceTick==null?"选拍":PlanePen109(roadTool)?"选 X / Z":roadTool=="airhold"&&trail!=null?"同轨确认":"选 X";
            if(r.Width>=180)Print(phase,r.Right-80,r.Y+17,sliceTick==null?SkySoft109:Amber,false,12,54);
        }
        Print("Tab",r.Right-28,r.Y+17,SkySoft109,true,12,38);
        if(bar.Act!=null)Print("中心 X "+bar.Head.Cell(1)+"   ·   Z "+bar.Head.Cell(3),
            r.Center.X,r.Bottom-14,Mint,false,12,r.Width-16);
        var fields=bar.Fields;
        for(int j=0;j<fields.Length;j++){
            int k=fields[j];var cell=BarField110(bar,r,0,j);
            var label=road.PanelText(fieldNames110[k],12,SkySoft109,BarFace110,cell.X-r.X-17);
            label.Draw(g,new Point(r.X+13,cell.Center.Y-label.Height*.5));
        }
        void Column(int i,string title,AirSite110 n){
            var top=BarField110(bar,r,i,0);
            if(bar.Columns>1)Print(title,top.Center.X,r.Y+42,Mint,false,12,top.Width);
            for(int j=0;j<fields.Length;j++){
                int k=fields[j];var cell=BarField110(bar,r,i,j);
                g.DrawRectangle(Ink,SkyEdge109,cell,4,4);
                Print(n.Cell(k),cell.Center.X,cell.Center.Y,k==3?Mint:Text,true,14,cell.Width-7);
            }
        }
        Column(0,"起点",bar.Head);
        if(bar.Middle is {} mid)Column(1,"当前点",mid);
        if(bar.Tail is {} tail)Column(bar.Columns-1,"终点",tail);
    }
}
