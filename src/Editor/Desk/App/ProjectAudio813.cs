using System.Threading.Tasks;
using Sound= AStudio.ProjectSound813;

namespace AStudio;

internal sealed partial class DesktopWindow
{
    Sound.State sound813=new(0,null,null);
    bool pendingSound813,openingPack813,packing813;
    string? lastPackage813;
    string SoundKey813=>store.AllowInbox?session.Track:Path.GetFileName(LabFiles.RunRoot)+"-"+session.Track;

    void StoreSound813(bool require=false){
        if(!pendingSound813)return;
        try{
            Sound.Save(SoundKey813,session.Doc.SourceHash,sound813);
            pendingSound813=false;
        }catch(Exception ex)when(!require&&ex is not OutOfMemoryException){
            TransportWarning("音频设置未保存 · "+ex.Message);
        }
    }
    void SetSound813(Sound.State value,bool persist){
        sound813=value;
        session.ProjectOffset813=value.OffsetMs;
        delay=value.OffsetMs/1000d;
        ResetDelay();
        pendingSound813=persist;
        if(persist)StoreSound813();
        if(target932!=null)RefreshTitle932();
    }
    void UpdateOffset813(int ms){
        if(ms==sound813.OffsetMs)return;
        sound813=sound813 with{OffsetMs=ms};
        session.ProjectOffset813=ms;
        delay=ms/1000d;pendingSound813=true;
        StoreSound813();
        if(target932!=null)RefreshTitle932();
    }
    void RestoreSound813(Sound.State? imported=null){
        if(closed)return;
        try{
            if(imported!=null){
                StopClock();ForgetSong();
                SetSound813(imported,true);
            }else if(Sound.TryRead(SoundKey813,session.Doc.SourceHash,out var local)){
                SetSound813(local,false);
            }else{
                var raw=DeskSeeds.Open(session.Track);
                double seconds=MargreteBinary.NativeOffset813(raw)??0;
                sound813=new(MargreteBinary.DisplayOffset813(seconds),null,null);
                session.ProjectOffset813=null;
                delay=seconds;ResetDelay();
            }
            if(sound813.Song!=null)_=LoadBound813(sound813,null);
        }catch(Exception ex)when(ex is not OutOfMemoryException){
            TransportWarning("未恢复音频设置，谱面仍可编辑 · "+ex.Message);
        }
    }
    async Task LoadBound813(Sound.State binding,string? selected){
        if(closed||loadingSong)return;
        if(Rolling)PauseRoad();
        int token=++songId;
        loadingSong=true;
        RefreshTransport();
        try{
            var (value,local)=await Task.Run(()=>{
                var item=selected==null?binding:Sound.CacheFile(selected,binding.OffsetMs);
                return (item,Sound.AudioPath(item));
            });
            if(closed||token!=songId)return;
            await audio.LoadAsync(local);
            if(closed||token!=songId)return;
            // The user may have changed Offset during the background decode.
            if(selected!=null)SetSound813(value with{OffsetMs=sound813.OffsetMs},true);
            songName=value.Song;
            if(!ViewingRoad)flatData=new PerspectiveData(session);
        }catch(OperationCanceledException){}
        catch(Exception ex)when(ex is not OutOfMemoryException){
            if(token==songId&&!closed)TransportWarning("音频载入失败 · "+ex.Message);
        }finally{
            if(token==songId&&!closed){
                loadingSong=false;
                AudioExtentR2();
                if(selected!=null)FocusEditor();
            }
        }
    }

    // The chart snapshot is taken synchronously on the editing thread.
    // The bundle worker reads only that snapshot and immutable audio bytes.
    void ExportProject813(){
        if(packing813){session.Notify("前一份工程正在打包。");return;}
        if(loadingSong)throw new InvalidOperationException("请等音频载入完成再导出。");
        FlushCoord110();
        if(invalidCoord110&&coordCard110.IsVisible)
            throw new InvalidOperationException("请先修正属性栏内未保存的数字。");
        ApplyDelay();
        StoreSound813(true);
        var layer=book.Export(session);
        lastPath=DeskExports.Save(session.Doc,exports,layer);
        var title=CaptionTrack(session.Track);
        if(!DeskStore.GoodName(title))title=session.Track;
        lastPackage813=null;
        _=WriteBundle813(lastPath,title,sound813);
    }
    async Task WriteBundle813(string chart,string title,Sound.State s){
        packing813=true;
        buttons["export"].IsEnabled=false;
        try{
            string Write()=>ProjectPack813.Save(chart,title,s.OffsetMs,s.Song,
                s.Song==null?null:Sound.AudioPath(s),s.AudioHash);
            bool small=s.Song==null&&new FileInfo(chart).Length<=524288&&
                new FileInfo(Path.ChangeExtension(chart,".journal.json")).Length<=1048576;
            if(!small)session.Notify("正在打包 "+title+"，可以继续编辑。");
            lastPackage813=small?Write():await Task.Run(Write);
            if(!closed){
                var message=s.Song==null?"工程已导出":"工程已导出，含音乐";
                session.Notify($"{message} · Offset {s.OffsetMs} ms · data/exports/{Path.GetFileName(lastPackage813)}");
            }
        }catch(Exception ex)when(ex is not OutOfMemoryException){
            if(!closed)TransportWarning("单文件打包失败，原 F8 文件组已保存在 data/exports。"+ex.Message);
        }finally{
            packing813=false;
            if(!closed)SaveButtons();
        }
    }
}
