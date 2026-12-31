using Avalonia.Threading;
namespace AStudio;

// The real clock is monotonic. Timer ticks only wake the state machine.
// Only immutable archive reads can run in the background. All publication
// and callbacks stay on the UI thread. Close and cancellation drain the reader.
internal sealed partial class DeskCheckpoint : IDisposable
{
    // Count real minutes from opening the desk or re-enabling autosave.
    // Playback, edits and explicit saves never shift the next boundary.
    const int IntervalMs=60_000, PollMs=200;
    readonly Func<long> now;
    readonly Func<bool> dirty;
    readonly Action save;
    readonly Action? verifyClean;
    readonly Action<string> report;
    readonly DispatcherTimer? timer;
    readonly DeskStore? desk;
    DeskStore.ArchiveReview816? review;
    long periodStart;
    bool writing,disposed;
    internal bool AutoSave813{get;private set;}=true;
    internal Func<bool>? AfterMinute932{get;set;}
    internal bool StorageFault{get;private set;}
    internal string? LastSaveError{get;private set;}
    internal bool SharedFile{get;private set;}
    void ClearSaveError(){
        StorageFault=false;
        SharedFile=false;
        LastSaveError=null;
    }

    internal DeskCheckpoint(DeskStore store,Action<string> report)
        :this(()=>store.HasUnsaved,store.SaveAll,report,()=>Environment.TickCount64){
        VerifyUI();
        desk=store;
        // DeskStore preflights all opened archives and skips unchanged slots.
        verifyClean=store.SaveAll;
        timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(PollMs)};
        timer.Tick+=Tick;
        timer.Start();
    }

    // A clock and storage adapter exercise the exact same scheduling code
    // in the headless checks. Do not initialize Avalonia in that path.
    DeskCheckpoint(Func<bool> dirty,Action save,Action<string> report,Func<long> now){
        this.dirty=dirty;
        this.save=save;
        this.report=report??throw new ArgumentNullException(nameof(report));
        this.now=now;
        periodStart=now();
    }

    static void VerifyUI(){
        if(!Dispatcher.UIThread.CheckAccess())throw new InvalidOperationException("工作台保存需在界面线程运行");
    }

    internal void SetAutoSave813(bool enabled){
        ObjectDisposedException.ThrowIf(disposed,this);
        if(timer!=null)VerifyUI();
        if(AutoSave813==enabled)return;
        AutoSave813=enabled;
        if(enabled){
            periodStart=now();
            timer?.Start();
        }else{
            timer?.Stop();
            DropReview816();
        }
    }
    void DropReview816(){review?.Dispose();review=null;}

    internal void Changed(){
        // Keep the host notification thread check. At each minute boundary
        // the store itself knows whether any revision needs saving.
        if(disposed)return;
        if(timer!=null)VerifyUI();
    }

    void Tick(object? sender,EventArgs args){
        if(disposed||writing||!AutoSave813)return;
        if(review is {Ready:false})return;
        long elapsed=now()-periodStart;
        if(elapsed<IntervalMs&&review==null)return;
        // Consume missed minutes together before checking the store, even
        // if it is clean or saving fails. Never queue a catch-up burst.
        periodStart+=elapsed/IntervalMs*IntervalMs;
        Write(false);
    }

    internal void Flush(){
        ObjectDisposedException.ThrowIf(disposed,this);
        if(timer!=null)VerifyUI();
        if(writing)throw new InvalidOperationException("保存正在进行，请稍后重试");
        // An explicit save or close works immediately with either setting.
        // Propagate failure so the host can leave the document open.
        Write(true);
    }

    internal void SaveCurrent(DeskStore store,string id,Document expected,RevisionKey displayed){
        ObjectDisposedException.ThrowIf(disposed,this);
        if(timer!=null)VerifyUI();
        if(!StorageFault||writing)throw new InvalidOperationException("请等待全量保存结果");
        writing=true;
        try{
            store.SaveCurrent(id,expected,displayed);
            // StorageFault remains latched until SaveAll succeeds.
        }finally{writing=false;}
    }

    void Write(bool manual){
        string? message=null;
        writing=true;
        var prepared=review;
        review=null;
        try{
            if(!dirty()){
                // Only explicit saves preflight unchanged archives.
                if(manual){
                    verifyClean?.Invoke();
                    ClearSaveError();
                    return;
                }
            }else{
                if(prepared!=null)desk!.SavePrepared816(prepared);
                else if(!manual&&desk!=null&&(review=desk.BeginReview816())!=null)return;
                else save();
                if(disposed)return;
                if(dirty())throw new IOException("仍有修订等待保存");
                ClearSaveError();
                if(!manual)message="已自动保存";
            }
        }catch(ObjectDisposedException)when(!manual){
            Dispose();
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or ChartEditException){
            bool firstError=!StorageFault;
            StorageFault=true;
            LastSaveError=e.Message;
            SharedFile=e is IOException&&((e.HResult&0xffff) is 32 or 33);
            if(manual)throw;
            if(firstError)message="自动保存失败，已保留未保存修订，下个周期重试。"+e.Message;
        }finally{prepared?.Dispose();writing=false;}
        if(!disposed&&!manual&&!StorageFault&&AfterMinute932?.Invoke()==true)return;
        if(!disposed&&message!=null)report(message);
    }

    public void Dispose(){
        if(disposed)return;
        if(timer!=null)VerifyUI();
        disposed=true;
        timer?.Stop();
        if(timer!=null)timer.Tick-=Tick;
        DropReview816();
    }
}
