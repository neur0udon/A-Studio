using System.Diagnostics;
namespace AStudio;

// One writer per vault. Document commits append to the in-memory ledger.
// Periodic flushes coalesce edits. Even the short flush includes a complete
// snapshot, so there is no weaker second format for recovery to interpret.
internal sealed class AutoCheckpoint : IDisposable
{
    readonly Document document;
    readonly Func<int> durable;
    readonly Action flush;
    readonly Func<long> now;
    readonly CancellationTokenSource stop=new();
    readonly Task worker;
    readonly object gate=new();
    long last;
    int baseline;
    bool stopped;
    internal sealed record State(int Revision,int Writes,int Failed,string Trigger,string? Error);
    State state;
    internal State Status=>Volatile.Read(ref state);

    internal AutoCheckpoint(Vault v,Func<long>? clock=null)
        :this(v.RecoveryOnly?throw new InvalidOperationException("损坏链只可恢复到独立副本"):v.Doc,v.DurableFor,_=>v.FlushBackground(),clock){}
    internal AutoCheckpoint(Project p,Func<long>? clock=null)
        :this(p.Doc,p.DurableFor,p.FlushCurrent,clock){}
    AutoCheckpoint(Document doc,Func<Document,int> read,Action<Document> store,Func<long>? clock){
        document=doc;durable=()=>read(doc);flush=()=>store(document);now=clock??(()=>Environment.TickCount64);
        last=now();baseline=durable();
        state=new(baseline,0,0,"open",null);
        // Tests with an injected monotonic clock advance the same code synchronously.
        worker=clock!=null?Task.CompletedTask:Task.Run(Loop);
    }
    async Task Loop(){
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(1));
        try{
            while(await timer.WaitForNextTickAsync(stop.Token).ConfigureAwait(false)){
                if(!Pulse()&&Status.Trigger=="stale")return;
            }
        }catch(OperationCanceledException)when(stop.IsCancellationRequested){}
    }
    internal bool Pulse(bool force=false){
        if(document.IsExclusive)throw new ChartEditException("LOCK_ORDER","须在文档编辑结束后刷新检查点");
        lock(gate){
            ObjectDisposedException.ThrowIf(stopped,this);
            if(state.Trigger=="stale")return false;
            try{
                var before=durable();
                var current=document.View.Key.Revision;
                if(current==before){
                    if(before!=state.Revision||state.Error!=null)Volatile.Write(ref state,state with{Revision=before,Trigger="saved",Error=null});
                    return true;
                }
                long tick=now();
                var reason=force?"close":current-baseline>=100?"100-groups":
                    tick-last>=60000?"60-seconds":"timer";
                flush();
                int after=durable();
                if(after<current)throw new IOException($"检查点未推进至请求修订 {current}");
                if(reason!="timer"){last=tick;baseline=after;}
                Volatile.Write(ref state,new(after,state.Writes+(after==before?0:1),state.Failed,reason,null));
                if(force&&after!=document.View.Key.Revision)
                    throw new IOException("关闭期间出现更新修订，保留会话，请重试刷新");
                return true;
            }catch(Exception e)when(e is ChartEditException {Code:"STALE"} or ObjectDisposedException){
                // A conflicting newer edit of this document is retryable. An
                // old binding (closed or switched track) must never run again.
                try{
                    int revision=durable();
                    Volatile.Write(ref state,state with{Revision=revision,Failed=state.Failed+1,Error=e.Message});
                    return false;
                }catch(Exception closed)when(closed is ChartEditException {Code:"STALE"} or ObjectDisposedException){}
                Volatile.Write(ref state,state with{Trigger="stale",Failed=state.Failed+1,Error=e.Message});
                return false;
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ChartEditException or InvalidDataException){
                Volatile.Write(ref state,state with{Failed=state.Failed+1,Error=e.Message});
                return false;
            }
        }
    }
    public void Dispose(){
        if(document.IsExclusive||Monitor.IsEntered(gate))
            throw new ChartEditException("LOCK_ORDER","检查点回调或文档事务中不可同步等待定时器退出");
        lock(gate){if(stopped)return;stop.Cancel();}
        worker.GetAwaiter().GetResult();
        lock(gate){
            if(stopped)return;
            if(!Pulse(true)&&state.Trigger!="stale")throw new IOException($"修订 {state.Revision+1} 起尚未持久化，{state.Error}");
            stopped=true;stop.Dispose();
        }
    }
}
