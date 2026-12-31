using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using System.Threading.Tasks;

namespace AStudio;

internal sealed partial class DesktopWindow
{
    // The catalog is recovery storage. A file target is obtained from a
    // successful picker open only, never from the last sheet or a manifest.
    sealed record SavedState932(RevisionKey Key,int Lines,ProjectSound813.State Sound);
    sealed record Target932(string Path,ProjectPack813.Info Info,SavedState932 Saved);
    sealed record Write932(Target932 Destination,SavedState932 State,Task<ProjectPack813.Info> Result,bool Automatic);
    sealed record Next932(SavedState932 State,DeskExports.FileSnapshot932 Copy,bool Automatic);
    Target932? target932;
    Write932? write932;
    Next932? next932;
    string? failure932;

    SavedState932 Current932()=>new(session.Doc.View.Key,book.Serial,sound813);
    bool Pending932=>target932 is {} t&&(write932!=null||t.Saved.Key!=session.Doc.View.Key||t.Saved.Lines!=book.Serial||t.Saved.Sound!=sound813);
    string FileLabel932=>target932==null?"":Path.GetFileName(target932.Path);
    string FileStatus932=>failure932!=null?"写回失败":write932!=null?"写回中":Pending932?"待写回":"已写回";
    static ProjectSound813.State Embedded932(ProjectPack813.Info info)=>new(info.OffsetMs,info.Song,info.AudioHash);

    void RefreshTitle932(){
        string name=target932==null?CaptionTrack(session.Track):FileLabel932;
        string file=target932==null?"":"   ·   "+FileStatus932;
        Title=$"{titlePrefix}   ·   {name}   ·   r{session.Doc.View.Key.Revision}{(session.HasUnsaved||Pending932?" *":"")}{file}";
    }

    static async Task<IStorageFolder?> Home932(IStorageProvider storage){
        string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if(string.IsNullOrEmpty(desktop))return null;
        string folder=Path.Combine(desktop,"A Studio 谱面");
        return await storage.TryGetFolderFromPathAsync(Directory.Exists(folder)?folder:desktop);
    }

    async Task<string?> PickProject932(){
        using var folder=await Home932(StorageProvider);
        var selection=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{
            Title="打开 .astudio 工程 · 保存将写回所选文件",AllowMultiple=false,SuggestedStartLocation=folder,
            FileTypeFilter=[new FilePickerFileType("A Studio 工程"){Patterns=["*.astudio"]}]
        });
        if(selection.Count==0)return null;
        using var item=selection[0];
        return item.TryGetLocalPath()??throw new InvalidDataException("请选择本地 .astudio 工程。");
    }

    internal async void PromptProject932(){
        if(closed||modal)return;
        bool cancelled=false;
        modal=true;
        try{
            var file=await PickProject932();
            if(file==null){cancelled=true;return;}
            Report("正在核对谱面、编辑历史和音乐 · "+Path.GetFileName(file));
            await OpenProject932(file);
        }catch(Exception e)when(e is not OutOfMemoryException){
            Update("打开失败，未关联工程文件。"+e.Message,true);
        }finally{
            modal=false;
            if(!closed){
                Redraw();RefreshRoadContext();FocusEditor();
                if(cancelled)ShowLibrary();
            }
        }
    }

    async Task OpenProject932(string path){
        PrepareImport816();
        var (offer,bundle)=await Task.Run(()=>{
            var o=store.PreviewPicked813(path);
            return (o,PrepareBundle813(o,false,Embedded932(o.Project!)));
        });
        if(closed)return;
        AcceptReady813(offer,bundle,null,null);
        BindFile932(offer);
    }

    void BindFile932(DeskStore.Offer offer){
        if(offer.Picked813 is not {} path||offer.Project is not {} source||pendingSound813||
           session.Track!=offer.Plan.Id||session.Doc.SourceHash!=offer.Plan.Hash)return;
        // A user-supplied replacement song is an edit even before the first note.
        target932=new(path,source,Current932() with{Sound=Embedded932(source)});
        failure932=null;
        ToolTip.SetTip(buttons["save"],"Ctrl+S · 写回 "+path);
        Report("已打开 "+FileLabel932+" · r"+session.Doc.View.Key.Revision+" · 保存将写回所选文件");
    }

    void Unbind932(){
        if(write932!=null||next932!=null)throw new InvalidOperationException("工程还在写回，请稍后再切换。");
        target932=null;failure932=null;
        ToolTip.SetTip(buttons["save"],"Ctrl+S · 保存工作台和历史");
    }

    void KeepLocal932(){
        if(failure932==null||target932==null||write932!=null)return;
        ApplyDelay();StoreSound813(true);book.RequireCurrent();checkpoint.Flush();
        Unbind932();
        Report("已保存到本机，原工程未更改。按 F8 可另存一份 .astudio。");
    }

    // The minute clock can have a clean native journal while path edits,
    // timing or Offset are still waiting for their first file checkpoint.
    bool AutoFile932(){
        if(closed||target932==null)return false;
        if(!Pending932)return true;
        try{
            StoreSound813(true);
            WriteFile932(true);
        }catch(Exception e)when(e is not OutOfMemoryException){
            Failed932(e);
        }
        return true;
    }
    void Failed932(Exception error){
        failure932=error.Message;
        Update("写回失败，工作台进度已保留。"+error.Message+" 可重试或点「仅留本机」。",true);
    }

    // Coalesce further requests into one immutable snapshot. Compare against
    // the in-flight save as well: the user may have reverted an Offset since
    // the previous click, before its bytes appeared on disk.
    void WriteFile932(bool automatic){
        if(target932 is not {} dest||!Pending932)return;
        if(dest.Saved.Key.Document!=session.Doc.View.Key.Document)
            throw new InvalidOperationException("当前稿件与写回目标不一致，请重新选择工程。");
        var state=Current932();
        if(write932?.State==state){next932=null;return;}
        if(next932?.State==state)return;
        var snapshot=DeskExports.Snapshot932(session,book,dest.Info.Title,sound813);
        var request=new Next932(state,snapshot,automatic);
        if(write932!=null){next932=request;return;}
        StartWrite932(dest,request);
    }

    void StartWrite932(Target932 dest,Next932 request){
        var task=Task.Run(()=>DeskStore.WritePicked932(dest.Path,dest.Info,request.Copy));
        var job=write932=new(dest,request.State,task,request.Automatic);
        failure932=null;
        RefreshTitle932();
        _=task.ContinueWith(_=>Dispatcher.UIThread.Post(()=>{
            if(write932!=job||closed)return;
            try{
                FinishWrite932(job);
                if(write932!=null)return;
                Report((job.Automatic?"已自动写回 ":"已写回 ")+FileLabel932+" · r"+job.State.Key.Revision+
                    (Pending932?" · 后续编辑待保存":""));
            }catch(Exception ex)when(ex is not OutOfMemoryException){Failed932(ex);}
        }),TaskScheduler.Default);
    }
    void FinishWrite932(Write932 job){
        var next=next932;
        next932=null;
        try{
            var updated=job.Result.GetAwaiter().GetResult();
            if(!ReferenceEquals(job.Destination,target932))throw new InvalidOperationException("写回目标已切换。");
            target932=job.Destination with{Info=updated,Saved=job.State};
            failure932=null;
        }catch(Exception e)when(e is not OutOfMemoryException){
            failure932=e.Message;
            throw new IOException("工程未写回。"+e.Message,e);
        }finally{write932=null;}
        if(next!=null)StartWrite932(target932!,next);
    }

    void FlushFile932(){
        if(target932==null)return;
        try{
            WriteFile932(false);
            while(write932 is {} job)FinishWrite932(job);
            RefreshTitle932();
        }catch(Exception e)when(e is not OutOfMemoryException){
            failure932=e.Message;
            throw new IOException("本机进度已保留，可重试或点「仅留本机」。"+e.Message,e);
        }
    }
}
