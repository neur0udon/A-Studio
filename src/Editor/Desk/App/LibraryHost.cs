using Avalonia.Controls;
namespace AStudio;

internal sealed partial class DesktopWindow
{
    string savedName="";
    string catalogNotice="";
    string CaptionTrack(string track)=>savedName!=""?savedName:track;
    readonly record struct Leaving(string Id,double Origin,double Range);
    Leaving? CaptureView()=>DeskSeeds.IsCopy(session.Track)&&store.AllowInbox?
        road.Data?.Frame.Key.Document==session.Doc.View.Key.Document?
            new(session.Track,Math.Clamp(road.Tick,0,DeskMotion.Limit-session.Range),session.Range):
            new(session.Track,session.Origin,session.Range):null;
    void RememberView(Leaving? state,bool active,string? suggested=null){
        if(state is not {} v)return;
        try{
            var entry=store.Remember(v.Id,v.Origin,v.Range,suggested);
            if(active)savedName=entry.Name;
        }catch(Exception e)when(e is not OutOfMemoryException){
            // A catalog failure cannot prevent saving a valid chart or closing the window.
            catalogNotice="  ·  稿件名称或视野未记录，谱面历史独立保存。";
            if(active&&savedName=="")savedName=DeskStore.Unnamed(v.Id);
        }
    }
    void Switched(Leaving? before,string? suggested=null){
        catalogNotice="";
        if(before is {} old&&old.Id!=session.Track)RememberView(before,false);
        if(before?.Id!=session.Track)savedName="";
        RememberView(CaptureView(),true,suggested);
    }

    LibraryDialog NewLibraryDialog()=>new(store,session.Track){Editor=this};
    async void ShowLibrary(){
        if(closed||modal||!store.AllowInbox)return;
        if(session.Router.Control.Pattern!=null){Update(DeskCommands.ResolvePattern,true);return;}
        if(session.Router.Captured){Update("请先完成拖动，或按 Esc 取消。",true);return;}
        try{
            modal=true;
            PrepareCopy();
            var dialog=NewLibraryDialog();
            await dialog.ShowDialog(this);
            if(!dialog.Committed)Report("已返回画布，选区和定位保持不变。");
        }catch(Exception e){session.Error(e);}
        finally{modal=false;if(!closed){Redraw();RefreshRoadContext();FocusEditor();}}
    }

    void ResumeSheet(DeskStore.Sheet sheet)=>OpenSavedSheet(sheet,null);
    void OpenSavedSheet(DeskStore.Sheet sheet,PreparedSong? song){
        if(session.Router.Captured||session.Router.Control.Pattern!=null)
            throw new InvalidOperationException("请先结束当前手势或预览，再切换谱面。");
        ApplyDelay();StoreSound813(true);checkpoint.Flush();FlushFile932();
        var before=CaptureView();
        var position=store.Resume(sheet);
        bool same=session.Track==sheet.Id&&ReferenceEquals(session.Doc,store.Open(sheet.Id));
        if(same){
            savedName=sheet.Name;
            if(song==null){Report("已核对当前谱面，保留选区和定位。");return;}
        }else{
            openingPack813=song!=null;
            try{session.Switch(sheet.Id);}finally{openingPack813=false;}
            StopInput();
            if(position is {} saved){session.Origin=saved.Origin;session.Range=saved.Range;}
            Switched(before);
            if(catalogNotice!="")savedName=sheet.Name;
        }
        if(song!=null){
            try{AttachSong91(song,same?sound813.OffsetMs:CurrentOffset91());}
            catch{if(!same)RestoreSound813();throw;}
            Report($"已为 {savedName} 关联 {songName}  ·  Offset {sound813.OffsetMs} ms"+catalogNotice);
            return;
        }
        string why=position!=null?"已恢复上次视野":sheet.Last!=null?"提交已改变，未套用旧视野":"已打开存档";
        Report($"{why}  ·  {savedName}  ·  r{session.Doc.View.Key.Revision}  ·  {sheet.Id}"+catalogNotice);
    }

    int CurrentOffset91(){
        if(ProjectSound813.TryRead(SoundKey813,session.Doc.SourceHash,out var local))return local.OffsetMs;
        var seconds=MargreteBinary.NativeOffset813(DeskSeeds.Open(session.Track))??0;
        return MargreteBinary.DisplayOffset813(seconds);
    }

    // Only change the association once the selected chart, history and any layer
    // have all been accepted. ForgetSong also invalidates an older async decode.
    void AttachSong91(PreparedSong prepared,int offset){
        var binding=prepared.Binding with{OffsetMs=offset};
        ProjectSound813.Save(SoundKey813,session.Doc.SourceHash,binding);
        StopClock();ForgetSong();
        audio.UsePrepared(prepared.Clip);
        SetSound813(binding,false);
        songName=binding.Song;
        AudioExtentR2();
    }
}
