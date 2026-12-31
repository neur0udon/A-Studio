using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using System.Threading.Tasks;
namespace AStudio;

internal sealed partial class DesktopWindow
{
    // Finish edits while this window can still show an actionable error.
    // A clean document needs no second archive scan before the preview.
    void PrepareImport816(){
        FlushCoord110();
        if(invalidCoord110&&coordCard110.IsVisible)
            throw new InvalidOperationException("请先修正属性栏内未保存的数字。");
        ApplyDelay();StoreSound813(true);
        if(session.HasUnsaved||checkpoint.StorageFault)SaveStage();
        FlushFile932();
    }
    void PrepareCopy(){
        // The modal owner suppresses routing. Keep the active router, selection
        // and typed anchor intact until a different document actually opens.
        canvas.ResetGesture();keys.Cancel();session.Router.Cancel();
    }


    sealed record Prepared813(ProjectPack813.Contents Pack,ProjectSound813.State Sound,PreparedSong? Decoded);

    // Reopening a silent export must not erase a local association or an explicit offset.
    // If both copies carry different audio, let the user choose before switching.
    static ProjectSound813.State? ImportSound91(DeskStore.Offer offer){
        var info=offer.Project;
        if(offer.Existing&&ProjectSound813.TryRead(offer.Plan.Id,offer.Plan.Hash,out var local)){
            if(info?.Song!=null&&local.Song==null)
                return new(local.OffsetMs,info.Song,info.AudioHash);
            return local;
        }
        return info==null?null:new(info.OffsetMs,info.Song,info.AudioHash);
    }
    static Prepared813 PrepareBundle813(DeskStore.Offer offer,bool overrideSong,
        ProjectSound813.State? choice=null,CancellationToken token=default){
        var pack=DeskStore.CaptureProject813(offer);
        var info=pack.Meta;
        var sound=choice??ImportSound91(offer)!;
        PreparedSong? ready=null;
        if(!overrideSong&&pack.Music is {} audioBytes&&sound.AudioHash==info.AudioHash){
            token.ThrowIfCancellationRequested();
            var cached=ProjectSound813.CacheBytes(audioBytes,info.Song!,sound.OffsetMs);
            if(cached.AudioHash!=info.AudioHash)throw new InvalidDataException("工程音乐与清单不符。");
            // Validate the actual decoder and duration limit before committing any binding.
            var clip=DeskAudio.DecodeLocal(ProjectSound813.AudioPath(cached),token);
            token.ThrowIfCancellationRequested();
            ready=new(sound,clip);
        }
        return new(pack with{Music=null},sound,ready);
    }
    void AcceptCopy(DeskStore.Offer offer)=>
        AcceptReady813(offer,offer.Project==null?null:PrepareBundle813(offer,false),null,null);

    void AcceptReady813(DeskStore.Offer offer,Prepared813? prepared,PreparedSong? song,string? name){
        if(session.Router.Captured||session.Router.Control.Pattern!=null)
            throw new InvalidOperationException("请先结束当前手势或预览，再打开副本。");
        ApplyDelay();StoreSound813(true);checkpoint.Flush();FlushFile932();
        var previous=CaptureView();
        string id=offer.Plan.Id;
        var layers=prepared==null?DeskStore.ReadLayer(offer):prepared.Pack.Layer;
        Action? activate=null;
        store.StartWithRoute(offer,next=>{
            if(session.Track!=id||!ReferenceEquals(session.Doc,next))activate=session.PrepareSwitch(id,next);
        },prepared?.Pack);
        song??=prepared?.Decoded;
        bool bind=prepared!=null||song!=null;
        openingPack813=bind;
        try{activate?.Invoke();}finally{openingPack813=false;}
        if(target932!=null)Unbind932();
        try{
            Switched(previous,DeskSeeds.IsCopy(id)?name??DeskStore.Suggested(offer):null);
            // The path book is mounted during the redraw, after switching documents.
            Redraw();
            string message;
            if(prepared!=null){
                if(offer.Layer is {} ink&&layers!=null&&book.RestoreLayer(session,ink,layers,true)){
                    EndPath();AttachPaths();RefreshRoad();
                }
                message=$"已恢复 {savedName}  ·  r{session.Doc.View.Key.Revision}";
                if(offer.Layer!=null&&!offer.Existing)message+="  ·  从导入后的编辑开始撤销";
            }else message=RestoreCopyLayer91(offer,layers);
            if(song!=null)AttachSong91(song,prepared?.Sound.OffsetMs??CurrentOffset91());
            else if(prepared!=null)RestoreSound813(prepared.Sound);
            if(bind){
                if(pendingSound813)return;
                message+=$"  ·  Offset {sound813.OffsetMs} ms  ·  "+(sound813.Song??"未选择音频");
            }
            Report(message+catalogNotice);
        }catch{
            if(bind&&activate!=null)RestoreSound813();
            throw;
        }
    }

    string RestoreCopyLayer91(DeskStore.Offer offer,byte[]? layers){
        if(offer.FixedR8!=null&&offer.Existing&&(book.Serial>0||session.Doc.View.Key.Revision>0))
            return "已打开可编辑副本的本地进度。";
        if(offer.Layer is {} layer&&layers!=null){
            if(!book.Restore(session,layer,layers))return "已打开谱面，随附线稿与本地一致。";
            EndPath();AttachPaths();RefreshRoad();
            return offer.FixedR8 is int native?$"已转换 {layer.Count} 个可编辑对象，另有 {native} 个物件按原谱保留。":
                book.EditableRootR8?$"已还原 {layer.Count} 个工程对象。":
                $"已载入 {layer.Count} 项线稿与坐标，整组可撤销。";
        }
        return offer.History is {} log?$"已恢复并保存 r{log.Revision} · 可撤销 {log.Undo} · 可重做 {log.Redo}":
            offer.First!=null?"已补全 r0 登记":offer.Existing?"已打开原有历史":"已从副本建立起点 r0";
    }

    internal sealed partial class LibraryDialog
    {
        string? picked813,path,problem,checkError;
        ProjectSound813.State? sourceSound,preferred91,bundled91;
        DeskStore.Offer? offer;
        int sequence;
        bool checking,picking,retired;
        CancellationTokenSource? preparation;
        void Retire(){
            if(retired)return;
            retired=true;++sequence;preparation?.Cancel();CancelMeasurement();
        }
        void Populate(string? external,string? inboxName){
            picked813=external;
            string[] entries;
            try{entries=DeskStore.Choices();}
            catch(Exception e){problem="无法刷新收件夹 · "+e.Message;entries=[];}
            // Index 0 is the external choice only when a picker result exists.
            // A file with the same name in the inbox remains a distinct choice.
            choices.SelectedIndex=-1;
            choices.ItemsSource=external==null?entries:new[]{Path.GetFileName(external)}.Concat(entries).ToArray();
            choices.SelectedIndex=external!=null?0:inboxName==null?-1:Array.IndexOf(entries,inboxName);
            Location91();
        }
        string? External=>choices.SelectedIndex==0?picked813:null;
        void Location91(){
            location.Text=External==null?DeskStore.Inbox:Path.GetDirectoryName(External);
            location.CaretIndex=0;
            ToolTip.SetTip(location,location.Text);ToolTip.SetTip(choices,External??choices.SelectedItem);
        }
        void RefreshChoices(){
            bool had=Imported;
            string? name=choices.SelectedItem as string;
            problem=null;filling=true;
            try{Populate(External,name);}finally{filling=false;}
            if(Imported)_=Check();
            else if(had){
                SelectLocal(null,creating);
                problem="收件夹中的谱面已移除，请重新选择。";Edited();
            }else Edited();
        }
        async Task Check(){
            if(retired||preparation!=null||choices.SelectedItem is not string name)return;
            CancelMeasurement();
            int request=++sequence;
            bool native=name.EndsWith(".mgxc",StringComparison.OrdinalIgnoreCase);
            bool convert=native&&editableR8.IsChecked==true;
            string? file=External;
            problem=null;offer=null;sourceSound=null;checkError=null;checking=true;
            bool wasLocal=selected!=null;
            selected=null;checkedFirst=null;repair.IsVisible=false;
            expanded=false;
            aliasIO.Invalidate(true);
            filling=true;
            try{
                list.SelectedIndex=-1;Location91();
                if(!native)editableR8.IsChecked=false;
                if(wasLocal){alias.Text="";aliasIO.ClearHistory();automatic=true;}
            }finally{filling=false;}
            Edited();
            try{
                Editor?.PrepareImport816();
                var p=await Task.Run(()=>file!=null?owner.PreviewPath91(file,convert):
                    convert?owner.PreviewEditableR8(name):owner.PreviewCopy(name));
                if(retired||sequence!=request)return;
                preferred91=ImportSound91(p);
                bundled91=p.Project is {} embedded?Embedded932(embedded):null;
                // A picker opens the actual file. Even an intentionally silent
                // package must not acquire a cached song merely by closing it.
                sourceSound=p.Picked813!=null&&bundled91!=null?bundled91:preferred91;
                offer=p;
                if(Naming&&(automatic||string.IsNullOrWhiteSpace(alias.Text)))AutoName(DeskStore.Suggested(p));
            }catch(Exception e){
                if(retired||sequence!=request)return;
                offer=null;checkError=e.Message;
            }finally{if(!retired&&sequence==request){checking=false;Edited();}}
        }
        void ShowImport(){
            enter.Content="导入工程";
            if(offer is not {} p){
                title.Text=checking?"正在预检…":"预检未通过";
                meta.Text=checkError??"正在核对谱面、附件和本地历史。";
                Message(checkError!=null?"请重新选择文件，或修正后点「预检」。":"确认导入前，当前谱面不会被替换。",checkError!=null);
                return;
            }
            var plan=p.Plan;
            string mode=p.Existing?"保留匹配的本地记录":"导入为独立副本";
            if(p.Project is {} bundle){
                if(p.Picked813!=null)enter.Content="打开并写回";
                var rev=Math.Max(p.History!.Revision,p.Prior?.Revision??0);
                title.Text=$"{bundle.Title}  ·  r{rev}";
                meta.Text=p.Layer is {} snap?$"工程层 {snap.Count} 项  ·  {mode}":
                    $"可撤销 {p.History.Undo}  ·  可重做 {p.History.Redo}  ·  {mode}";
                Message(path!=null?"将使用自选音频，保留谱面的 Offset。":
                    sourceSound?.Song==null?"工程未附音乐，可在这里补选，也可以先导入谱面。":
                    useOther91.IsVisible?"本机和工程内的设置不同，确认后使用上方显示的音频和 Offset。":
                    bundle.Song==null?"沿用同一工程在本机已关联的音频。":
                    p.Picked813!=null?"手动保存和自动保存都会写回选中的 .astudio。":"已识别工程内的音频，可以直接导入。");
            }else{
                enter.Content=p.First!=null?"补全 r0 登记":p.Existing?"打开原进度":"从副本起稿";
                title.Text=$"预检通过  ·  {plan.Objects} 个物件";
                meta.Text=$"可编辑短键 {plan.Editable} 枚  ·  {mode}";
                if(p.FixedR8 is int keep&&p.Layer is {} moved){
                    title.Text=$"已转换 {moved.Count} 个物件  ·  保留原生 {keep} 个";
                    if(!p.Existing)enter.Content="建立可编辑副本";
                }else if(p.History is {} log){
                    title.Text=$"恢复 r{log.Revision}  ·  可撤销 {log.Undo}  ·  可重做 {log.Redo}";
                    meta.Text=mode+(log.Dirty?"  ·  含导出时未保存的修改":"");
                    if(p.Prior?.Revision!=log.Revision)enter.Content="恢复历史";
                }
                if(p.FixedR8==null&&p.Layer is {} ink)meta.Text+=$"  ·  {ink.Count} 条线稿";
                Message(plan.AppendBlock!=null?"谱面末行或尾列不完整，不能追加短键。":
                    p.History!=null||p.Layer!=null?"已核对随附文件，原谱保持不变。":
                    "保留原生长线时可预览和导出，勾选转换可在画布编辑支持的物件。",plan.AppendBlock!=null);
            }
        }
        async Task<string?> ChooseChart(){
            using var folder=await Home932(StorageProvider);
            var result=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{
                Title="选择谱面文件",AllowMultiple=false,SuggestedStartLocation=folder,
                FileTypeFilter=[new FilePickerFileType("A Studio / Margrete"){Patterns=["*.astudio","*.mgxc"]}]
            });
            if(result.Count==0)return null;
            using var item=result[0];
            return item.TryGetLocalPath()??throw new InvalidDataException("请选择本地 .astudio 或 .mgxc 文件。");
        }
        async void ChooseFile(bool chart){
            if(retired||picking||preparation!=null||Changed()||Awaiting())return;
            picking=true;Edited();
            try{
                var file=await (chart?ChooseChart():PickSongFile(this));
                if(retired||file==null)return;
                if(chart){
                    filling=true;try{Populate(file,null);}finally{filling=false;}
                    _=Check();
                }else SelectFile(file);
            }catch(Exception e){problem=e.Message;}
            finally{
                picking=false;
                if(!retired){
                    Edited();
                    if(Naming&&!chart){alias.Focus();if(automatic)alias.SelectAll();}
                }
            }
        }
        void AutoName(string proposed){
            string name=string.Concat(proposed.Trim().EnumerateRunes().Take(60)).TrimEnd();
            filling=true;
            try{alias.Text=DeskStore.GoodName(name)?name:"";aliasIO.ClearHistory();automatic=true;}
            finally{filling=false;}
        }
        void SelectFile(string? file){
            if(retired||preparation!=null)return;
            if(NewSheet&&(path!=null||file==null))ResetTiming();
            path=file;problem=null;
            if(file!=null&&NewSheet){
                if(automatic||string.IsNullOrWhiteSpace(alias.Text))AutoName(Path.GetFileNameWithoutExtension(file));
                Measure(file);
            }
            Edited();
        }
        async void Accept(){
            if(retired||preparation!=null||Editor is not {} host||!enter.IsEnabled||!enter.IsEffectivelyEnabled)return;
            string? music=path,chosenName=Naming?alias.Text:null;
            var p=offer;var sheet=selected;var binding=sourceSound;var previous=host.session.Doc;
            using var source=new CancellationTokenSource();
            preparation=source;problem=null;Edited();
            try{
                PreparedSong? song=null;
                Prepared813? pack=null;
                if(NewSheet){
                    // A fast Enter waits for this selection only. Read the final
                    // field values after the UI has applied unedited suggestions.
                    await measuring;
                    if(retired||host.closed)return;
                    if(ReadTiming(out double bpm,out int offset) is {} error)throw new InvalidDataException(error);
                    if(music!=null){
                        var ready=measured??throw new InvalidDataException(audioError??"请重新选择音频。");
                        var state=await Task.Run(()=>ProjectSound813.CacheInspected(music,offset,ready.Hash,source.Token),source.Token);
                        if(retired||host.closed)return;
                        song=new(state,ready.Clip);
                    }
                    var timing=music==null&&bpm==120?null:new TempoText81([(0L,bpm)],[(0,4,4)]){BaseBpm813=bpm};
                    host.CreateTimedProject(new("B",chosenName!),song,timing,offset);
                    Committed=true;Retire();Close();
                    return;
                }
                if(music!=null)song=await Task.Run(()=>PrepareNewSong(music,source.Token),source.Token);
                if(retired||host.closed)return;
                if(p?.Project!=null)pack=await Task.Run(()=>PrepareBundle813(p,song!=null,binding,source.Token),source.Token);
                if(retired||host.closed)return;
                if(p!=null){
                    host.AcceptReady813(p,pack,song,chosenName);
                    host.BindFile932(p);
                }
                else if(sheet!=null)host.OpenSavedSheet(sheet,song);
                else return;
                Committed=true;Retire();Close();
            }catch(Exception e)when(e is not OutOfMemoryException){
                if(retired)return;
                if(!ReferenceEquals(host.session.Doc,previous)){
                    Committed=true;Retire();Close();
                    host.Report("谱面已切换，后续操作未完成 · "+e.Message);
                }else problem=e.Message;
            }finally{preparation=null;Edited();}
        }
    }
}
