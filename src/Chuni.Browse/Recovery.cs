using System.Diagnostics;
using System.Text.Json;
using static M11.WorkDocument;
namespace M11;
public sealed partial class Project
{
    sealed record Start(Guid Project,Guid Session,Track Base);
    sealed record Entry(Guid Session,Guid Track,Command Change);
    sealed record Checkpoint(Start Start,Command[] History);
    sealed record Checked<T>(T Body,string Digest);
    static byte[] Seal<T>(T body)=>Json(new Checked<T>(body,Hash(Json(body))));
    static T Unseal<T>(byte[] data){
        var item=Decode<Checked<T>>(data);
        if(Hash(Json(item.Body))!=item.Digest)throw new InvalidDataException("日志校验和不符");
        return item.Body;
    }
    string Active=>At($".editor/sessions/{Current.Id:N}.active");
    string LogDir(Guid id)=>At($".editor/logs/{id:N}");
    string CheckDir(Guid id)=>At($".editor/checkpoints/{id:N}");
    Journal? log;
    string activeHash="";
    public long Durable=>log?.Durable??Current.Revision;
    public long LastCheckpoint=>log?.LastCheckpoint??Current.Revision;
    public double WorstFlushMs=>log?.Worst??0;
    public bool Recovered {get;private set;}
    public long? MissingFrom {get;private set;}
    public long? MissingThrough {get;private set;}
    public bool JournalBehind=>log?.Delayed==true;
    internal string SessionLogs=>LogDir(log!.Start.Session);
    internal string Checkpoints=>CheckDir(log!.Start.Session);
    internal void Post(Command cmd)=>log?.Enqueue(cmd);
    public void Flush(){
        if(disposed)throw new ObjectDisposedException(nameof(Project));
        log?.Flush();
    }
    internal void TestElapsed(TimeSpan delta)=>log!.Pulse(delta.TotalSeconds);
    sealed class Journal:IDisposable
    {
        readonly Project p;
        internal readonly Start Start;
        readonly List<Command> history;
        readonly Queue<(Command Change,long Time)> queue=new();
        readonly object gate=new();
        readonly Timer timer;
        Task? writer;
        long checkpoint,last,clock=Stopwatch.GetTimestamp();
        double worst;
        bool stopping,due;
        public volatile string? Error;
        public long Durable=>Interlocked.Read(ref last);
        public long LastCheckpoint=>Interlocked.Read(ref checkpoint);
        public double Worst=>Volatile.Read(ref worst);
        public bool Delayed{get{lock(gate)return queue.TryPeek(out var head) && Stopwatch.GetElapsedTime(head.Time).TotalSeconds>=5;}}
        internal Journal(Project project,Start start,List<Command> previous){
            p=project;Start=start;history=previous;
            last=checkpoint=start.Base.Revision;
            if(previous.Count!=0){last=history[^1].Revision;CheckpointNow();}
            timer=new Timer(_=>Pulse(),null,500,500);
        }
        internal void Pulse(double extra=0){
            lock(gate){
                if(stopping)return;
                if(Durable>LastCheckpoint && Stopwatch.GetElapsedTime(Interlocked.Read(ref clock)).TotalSeconds+extra>=60)due=true;
                if(due || queue.Count>0)Schedule();
            }
        }
        internal void Enqueue(Command change){
            lock(gate){
                queue.Enqueue((change,Stopwatch.GetTimestamp()));
                if(!stopping)Schedule();
            }
        }
        void Schedule(){
            if(writer==null)writer=Task.Run(Drain);
        }
        void CheckpointNow(){
            var file=Path.Combine(p.CheckDir(Start.Session),$"{last:D16}.json");
            var data=Seal(new Checkpoint(Start,history.ToArray()));
            p.Fault("checkpoint",file);
            p.Atomic(file,data);
            Interlocked.Exchange(ref checkpoint,last);Interlocked.Exchange(ref clock,Stopwatch.GetTimestamp());
        }
        void Drain(){
            try{
                while(true){
                    (Command Change,long Time) item=default;
                    bool checkpointNow;
                    lock(gate){
                        checkpointNow=due && last>checkpoint;
                        due=false;
                        if(!checkpointNow && !queue.TryPeek(out item)){Error=null;writer=null;return;}
                    }
                    if(checkpointNow){CheckpointNow();continue;}
                    var c=item.Change!;
                    if(c.Revision!=last+1)throw new IOException("日志修订序号不连续");
                    string file=Path.Combine(p.LogDir(Start.Session),$"{c.Revision:D16}.json");
                    p.Fault("log",file);
                    p.Atomic(file,Seal(new Entry(Start.Session,Start.Base.Id,c)));
                    history.Add(c);
                    Volatile.Write(ref worst,Math.Max(worst,Stopwatch.GetElapsedTime(item.Time).TotalMilliseconds));
                    Interlocked.Exchange(ref last,c.Revision);
                    lock(gate){queue.Dequeue();if(last-checkpoint>=100)due=true;}
                }
            }catch(Exception ex){
                lock(gate){
                    if(last>checkpoint && (last-checkpoint>=100 || queue.Count==0))due=true;
                    Error=$"写入失败 · 完整日志 r{last} · {ex.Message}";writer=null;
                }
            }
        }
        internal void Flush(){
            Task? wait;
            lock(gate){if(writer==null && (due || queue.Count>0))Schedule();wait=writer;}
            wait?.GetAwaiter().GetResult();
            lock(gate){
                if(Error!=null || queue.Count!=0 || due)throw new IOException(Error??"未刷新全部命令");
            }
        }
        public void Dispose(){
            Task? wait;
            lock(gate){stopping=true;timer.Dispose();wait=writer;}
            wait?.GetAwaiter().GetResult();
        }
    }
    void StartLog(){
        var active=Active;
        List<Command> accepted=[];
        string? previous=null;
        Track start=Current;
        if(File.Exists(active)){
            var data=Read(active);previous=Hash(data);
            try{
                var prior=Unseal<Start>(data);
                if(prior.Project!=manifest.ProjectId || prior.Base.Id!=Current.Id || prior.Base.Original!=Current.Original ||
                   prior.Base.Source!=Current.Source || prior.Base.Revision>Current.Revision || !ValidVersion(prior.Base))
                    throw new InvalidDataException("会话与当前工程或难度不匹配");
                var recovered=Recover(prior,accepted);
                if(recovered!=null){
                    Document=recovered;Recovered=true;Document.Mark("");start=prior.Base;
                }else accepted.Clear();
            }catch(Exception ex) when(ex is JsonException or InvalidDataException or FileNotFoundException or DirectoryNotFoundException){
                accepted.Clear();
                MissingFrom=Current.Revision+1;
                Notice+=$" 恢复索引不可用（{ex.Message}），已隔离旧会话，仅打开已存 r{Current.Revision}。r{MissingFrom} 起未恢复数量未知。";
            }
        }
        var seed=new Start(manifest.ProjectId,Guid.NewGuid(),start);
        NewFolder(LogDir(seed.Session));NewFolder(CheckDir(seed.Session));
        var bytes=Seal(seed);
        log=new Journal(this,seed,accepted);
        Atomic(active,bytes,previous,previous==null?null:At($".editor/sessions/{Guid.NewGuid():N}.prior"));
        activeHash=Hash(bytes);
    }
    WorkDocument? Recover(Start prior,List<Command> accepted){
        // Checkpoints carry the full command prefix and its original immutable base.
        // Re-run M0.4 and the independent diff for every group, including undo and redo.
        var basis=prior.Base;
        var work=Load(basis);
        var directory=LogDir(prior.Session);var checkpoints=CheckDir(prior.Session);
        using var h=PinLocal(directory);using var k=PinLocal(checkpoints);
        static long Number(string file)=>long.TryParse(Path.GetFileNameWithoutExtension(file),out var n) && n>0?n:
            throw new InvalidDataException("日志序号无效");
        var files=Directory.GetFiles(directory,"*.json").OrderBy(Number).ToArray();
        var snaps=Directory.GetFiles(checkpoints,"*.json").OrderByDescending(Number).ToArray();
        long high=files.Concat(snaps).Select(Number).DefaultIfEmpty(basis.Revision).Max();
        bool matches=work.Revision==Current.Revision && work.Chart.Info.Hash==Current.Hash;
        void Apply(Command change){
            work.Replay(change);
            if(work.Revision==Current.Revision){
                if(work.Chart.Info.Hash!=Current.Hash)throw new InvalidDataException("日志与当前已保存修订分叉");
                matches=true;
            }
            accepted.Add(change);
        }
        WorkDocument Reset(){
            var fresh=Load(basis);
            foreach(var cmd in accepted)fresh.Replay(cmd);
            return fresh;
        }
        foreach(var snap in snaps){
            try{
                var cp=Unseal<Checkpoint>(Read(snap));
                if(cp.Start!=prior || cp.History.Length==0 || cp.History[^1].Revision!=Number(snap))
                    throw new InvalidDataException("检查点身份错误");
                foreach(var cmd in cp.History)Apply(cmd);
                break;
            }catch(Exception){
                Notice+=" 损坏的检查点已跳过。";accepted.Clear();work=Reset();
                matches=work.Revision==Current.Revision && work.Chart.Info.Hash==Current.Hash;
            }
        }
        foreach(var file in files){
            long rev=Number(file);
            if(rev<=work.Revision)continue;
            try{
                var e=Unseal<Entry>(Read(file));
                if(e.Session!=prior.Session || e.Track!=Current.Id || e.Change.Revision!=rev)
                    throw new InvalidDataException("日志身份不符");
                Apply(e.Change);
            }catch(Exception ex){
                work=Reset();Notice+=" 已在首个坏组前停止 · "+ex.Message;break;
            }
        }
        long valid=matches?work.Revision:Current.Revision;
        if(high>valid){MissingFrom=valid+1;MissingThrough=high;}
        Notice+=$" 上次未正常退出 · 完整 r{valid} · "+(high>valid?$"未恢复 r{valid+1}–r{high}。":"已知记录无缺口。")+
            $"r{Math.Max(high,valid)+1} 起未入队或未落盘的数量未知。";
        if(!matches || work.Revision<=Current.Revision)return null;
        Notice+=" 已隔离恢复，按 Ctrl+S 才提交。";return work;
    }
    void Finish(bool discard){
        if(log==null)return;
        if(!discard)Flush();
        using var guard=ReadLocked(Active,true);
        if(Digest(guard)!=activeHash)throw new IOException("活动会话已被更改，保留现场");
        File.Move(Active,At($".editor/sessions/{log.Start.Session:N}."+(discard?"discarded":"closed")),false);
        log.Dispose();log=null;
    }
}
