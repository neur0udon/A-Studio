using System.Threading;
namespace AStudio;

internal sealed partial class DesktopWindow
{
    internal sealed record PreparedSong(ProjectSound813.State Binding,DeskAudio.Clip Clip);
    static PreparedSong PrepareNewSong(string path,CancellationToken token){
        DeskAudio.Clip? clip=null;
        var binding=ProjectSound813.CacheLocal(path,0,full=>clip=DeskAudio.DecodeLocal(full,token));
        token.ThrowIfCancellationRequested();
        return new(binding,clip!);
    }
    void CreateProject(DeskStore.BlankRequest request,PreparedSong? song)=>
        CreateTimedProject(request,song,null,song?.Binding.OffsetMs??0);
    void CreateTimedProject(DeskStore.BlankRequest request,PreparedSong? song,TempoText81? timing,int offset){
        if(closed)return;
        if(session.Router.Captured||session.Router.Control.Pattern!=null)
            throw new InvalidOperationException("请先完成当前手势或预览，再新建谱面。");
        ApplyDelay();
        StoreSound813(true);
        checkpoint.Flush();FlushFile932();
        var previous=CaptureView();
        Action? activate=null;
        store.StartBlank(request,(id,doc)=>{
            activate=session.PrepareSwitch(id,doc);
            // Stage the binding against the new identity before registering the sheet.
            if(timing!=null)PathBook.InitializeTiming(id,doc,timing);
            if(song!=null||offset!=0)ProjectSound813.Save(id,doc.SourceHash,song?.Binding??new(offset,null,null));
        });
        // ChangedDocument unloads the previous song. Skip its asynchronous restore
        // for a clip that was already decoded while the dialog was open.
        openingPack813=song!=null;
        try{activate!();}finally{openingPack813=false;}
        if(song!=null){
            audio.UsePrepared(song.Clip);
            SetSound813(song.Binding,false);
            songName=song.Binding.Song;
            AudioExtentR2();
        }
        StopInput();
        Switched(previous,request.Name);
        Report("已新建 "+savedName+(song==null?
            "  ·  0 个物件，选择短键后点画布放置。Ctrl+S 保存，F8 导出。":
            "  ·  音频已载入，按 Q 试听。")+catalogNotice);
    }

}
