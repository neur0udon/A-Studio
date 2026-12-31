using Avalonia.Media;
using M11;

namespace AStudio;

internal sealed partial class PreviewSurface
{
    // Replace only the existing face slots. Rails, other ground objects and
    // AIR stay in their original layers. Neither hit testing nor the journal
    // ever consumes this order. All scratch storage belongs to one surface.
    readonly record struct FaceSite(double Tick,double Center,bool Head);
    readonly record struct FaceSlot(Guid Id,int Row,int Node=0);
    readonly record struct SlideFace(InkPath? Path,int Row,int Node,double Width,bool Short,bool Picked,int Order,bool Skip=false){
        internal FaceSlot Slot=>new(Path?.Id??Guid.Empty,Row,Node);
    }
    readonly List<SlideFace> slideFaces=[];
    readonly Dictionary<FaceSite,int> faceGroups=[];
    readonly List<List<SlideFace>> facePool=[];
    readonly Dictionary<FaceSlot,SlideFace> faceAt=[];
    readonly Dictionary<double,bool> liftWidth=[];

    void AddFace(FaceSite site,InkPath? path,int row,int node,double width,bool modifier,bool picked){
        if(!faceGroups.TryGetValue(site,out int group)){
            group=faceGroups.Count;
            faceGroups.Add(site,group);
            if(group==facePool.Count)facePool.Add([]);
        }
        var faces=facePool[group];
        faces.Add(new(path,row,node,width,modifier,picked,faces.Count));
    }
    void PlanSlideFaces(PerspectiveData data,SightPlane plane,int first,int end,InkPath[]? preview=null){
        faceAt.Clear();
        int count=preview?.Length??onStage815.Count;
        if(count+end-first<2)return;
        bool mark=Editing&&!HideSelection;
        for(int k=0;k<count;k++){
            var path=preview==null?onStage815[k]:preview[k];
            bool tap=path.Pen=="tap"&&path.Ex;
            if(!tap&&path.Pen!="slide")continue;
            if(plane.Passed(path.Last)||path.First>plane.Far)continue;
            bool selected=mark&&Marked.Contains(path.Id)&&MarkedAction?.Id!=path.Id;
            bool whole=preview!=null||selected&&(tap||PartR5(path)<0);
            // Same slots and paint order as DrawInk, even with the start off screen.
            var (lo,stop)=VisibleInkNodes(plane,path);
            for(int i=stop-1;i>=lo;i--){
                var n=path.Nodes[i];
                if(!tap){
                    if(i==0&&(path.SharedHead813||HideSelection&&data.Coupled109.Contains(path.Id)))continue;
                    if(n.Guide&&!(i==path.Nodes.Length-1&&Air&&data.Combo.HasAirTail814(path)))continue;
                }
                AddFace(new(n.Tick,AirHeads110.KeyX(n.AxisX),i==0),path,-1,i,n.Width,tap,
                    whole||selected&&Parts.Touches(path.Id,i));
            }
        }
        if(data.Chart is {} chart)for(int j=end-1;j>=first;j--){
            int i=data.ByTime[j];
            var n=chart.Physical[i];
            bool tap=n.Kind==Kind.ExTap;
            if(!tap&&(n.Kind!=Kind.Slide||n.Role is not ("BG" or "ST" or "LC" or "EN")&&
                !(n.Role=="EX"&&Air&&data.Combo.NativeAirTail814(i))))continue;
            if(plane.Passed(n.Tick))continue;
            double left=data.LaneXR6(i),width=n.Width;
            if(WidthNote110 is {} live&&live.Index==i){
                left=WidthLaneR6(data,i,live.Shape);width=live.Shape.Width;
            }
            AddFace(new(n.Tick,AirHeads110.KeyX(left+width*.5),tap||n.Role=="BG"),null,i,0,width,tap,
                mark&&data.Selected.Contains(i));
        }
        for(int i=0;i<faceGroups.Count;i++){
            var group=facePool[i];
            if(group.Count>1)OrderSlideFaces(group,preview!=null);
            group.Clear();
        }
        faceGroups.Clear();
    }
    void OrderSlideFaces(List<SlideFace> group,bool preview){
        // Non-head plates have no EX companion. Lift only the selected
        // vertex, even when two narrow paths happen to have the same width.
        if(!group.Exists(static f=>f.Short)){
            slideFaces.Clear();
            slideFaces.AddRange(group);
            slideFaces.Sort(static (a,b)=>{
                int c=a.Picked.CompareTo(b.Picked);
                if(c==0)c=a.Width.CompareTo(b.Width);
                return c!=0?c:a.Order.CompareTo(b.Order);
            });
            for(int i=0;i<group.Count;i++){
                // A translucent drag overlay would show the rims underneath.
                var next=slideFaces[i];
                if(preview&&i<group.Count-1)next=next with{Skip=true};
                faceAt.Add(group[i].Slot,next);
            }
            slideFaces.Clear();
            return;
        }
        // MGXC stores an EX head as a BG plus an ExTap of exactly its
        // width. Move them together, leaving unrelated short taps alone.
        liftWidth.Clear();
        int heads=0;
        foreach(var face in group)if(!face.Short){
            liftWidth[face.Width]=liftWidth.GetValueOrDefault(face.Width)||face.Picked;
            heads++;
        }
        if(heads<2)return;
        slideFaces.Clear();
        foreach(var face in group){
            if(!liftWidth.ContainsKey(face.Width))continue;
            if(face.Picked)liftWidth[face.Width]=true;
            slideFaces.Add(face);
        }
        slideFaces.Sort((a,b)=>{
            int c=liftWidth[a.Width].CompareTo(liftWidth[b.Width]);
            if(c==0)c=a.Width.CompareTo(b.Width);
            if(c==0)c=a.Short.CompareTo(b.Short);
            if(c==0)c=a.Picked.CompareTo(b.Picked);
            return c!=0?c:a.Order.CompareTo(b.Order);
        });
        int k=0;
        foreach(var original in group){
            if(!liftWidth.ContainsKey(original.Width))continue;
            var next=slideFaces[k++];
            if(next.Short&&liftWidth[next.Width])next=next with{Picked=true};
            faceAt.Add(original.Slot,next);
        }
        slideFaces.Clear();
    }
    bool PaintStackSlot(DrawingContext g,SightPlane p,FaceSlot slot){
        if(faceAt.Count==0||!faceAt.TryGetValue(slot,out var face))return false;
        if(face.Skip)return true;
        if(face.Path is {} path){
            if(face.Short)PaintProjectTap(g,p,path,face.Picked);
            else PaintInkVertex(g,p,path,face.Node,face.Picked);
        }else DrawNote(g,Data!,p,Data!.VisibleNodeR6(face.Row),face.Row,face.Picked);
        return true;
    }

    internal void DrawBatchGround(DrawingContext g,SightPlane p,InkPath[] moved){
        int count=0,elevated=0,paths=0,selected=0;
        PlanSlideFaces(Data!,p,0,0,moved);
        try{
            foreach(var v in moved)if(v.Pen=="slide")
                DrawInk(g,p,v,true,ref count,ref elevated,ref paths,ref selected,true,false);
            FinishStrips(g);
            foreach(var v in moved)if(!v.Sky)
                DrawInk(g,p,v,true,ref count,ref elevated,ref paths,ref selected,v.Pen!="slide",true);
        }finally{faceAt.Clear();}
    }
}
