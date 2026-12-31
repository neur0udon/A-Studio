namespace AStudio;

internal sealed partial class DesktopWindow {
    // Imported MGXC rows retain their original layer protections. The ordinary
    // Tap brush can still add a separate project key on the perspective road.
    bool ProjectTapR8(Request request)=>roadTool=="tap"&&!exEnabled&&!session.Doc.View.NativeLayers&&
        (request is {Action:EditKind.Add,Kind:Variant.Tap}||
         request is {Action:EditKind.Fill,FillNotes:{Length:>0} notes}&&notes.All(n=>n.Kind==Variant.Tap));

    Availability PlacementR8(RevisionKey key,Request request){
        if(!ProjectTapR8(request))return StageRouter.Control.Can(key,request);
        if(key!=session.Doc.View.Key||road.Data?.Frame.Key!=key)
            return new(false,"STALE","谱面已变化，请重新选择落点。");
        if(book.Error is {} error)return new(false,"READ_ONLY",error);
        static bool Fits(long tick,int x,int width)=>tick>=0&&tick<=DeskMotion.Limit&&
            width is >=1 and <=16&&x>=0&&x<=16-width;
        if(request.Action==EditKind.Fill){
            var notes=request.FillNotes!;
            if(notes.Length is <2 or >1024)return new(false,"GROUP_SIZE","一次填充需要 2 至 1024 枚音符。");
            for(int i=0;i<notes.Length;i++){
                var note=notes[i];
                if(!Fits(note.Tick,note.X,note.Width)||i>0&&note.Tick<=notes[i-1].Tick)
                    return new(false,"BOUNDS","填充范围或拍点顺序无效。");
            }
        }else if(!Fits(request.Ticks,request.Lanes,request.Width))
            return new(false,"BOUNDS","落点超出可写范围。");
        return new(true,"OK","");
    }

    void PlaceProjectTapR8(RevisionKey key,Request request){
        var allowed=PlacementR8(key,request);
        if(!allowed.Enabled)throw new InvalidOperationException(allowed.Reason);
        static InkPath Tap(long tick,int x,int width)=>new(Guid.NewGuid(),"tap",false,[new PenNode(tick,x,width)]);
        if(request.Action==EditKind.Fill){
            // Include both endpoints in one publication and one undo step.
            PathSave("edit",request.FillNotes!.Select(n=>Tap(n.Tick,n.X,n.Width)).ToArray(),[]);
        }else{
            var tap=Tap(request.Ticks,request.Lanes,request.Width);
            PathSave("edit",[tap],[]);
            SelectPath(tap);
        }
    }
}
