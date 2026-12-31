namespace AStudio;

internal sealed partial class DeskCheckpoint
{
    internal static void Test(string directory){
        // Test with the dispatcher absent. All deadlines below are simulated,
        // while the final store round trip performs real isolated writes.
        int assertions=0;
        void Need(bool ok,string reason){
            if(!ok)throw new InvalidDataException("工作台检查点 · "+reason);
            assertions++;
        }
        long t=0;
        bool changed=false;
        var reports=new List<string>();
        var saves=new List<long>();
        int reads=0;
        using(var periodic=new DeskCheckpoint(()=>{reads++;return changed;},()=>{saves.Add(t);changed=false;},reports.Add,()=>t)){
            void At(long ms){t=ms;periodic.Tick(null,EventArgs.Empty);}
            Need(periodic.AutoSave813,"工作台默认开启自动保存");
            At(59_999);
            Need(reads==0,"不足一分钟不检查存档");
            At(60_000);At(60_000);
            Need(reads==1&&saves.Count==0&&reports.Count==0,"干净的周期只检查一次，不写入也不提示");
            t=119_999;changed=true;periodic.Changed();At(t);
            Need(changed&&saves.Count==0,"干净周期结束后仍等到下个边界");
            At(120_000);
            Need(!changed&&saves.SequenceEqual([120_000L]),"临近边界的编辑不会推迟保存");
            t=125_000;changed=true;periodic.Changed();periodic.Flush();
            Need(!changed&&saves.Last()==125_000&&reports.Count==1,"主动保存立即生效且无自动提示");
            for(long ms=125_100;ms<=180_000;ms+=100){
                t=ms;changed=true;periodic.Changed();
                if(ms==179_900)periodic.SetAutoSave813(true);
                At(ms);
            }
            Need(!changed&&saves.SequenceEqual([120_000L,125_000L,180_000L]),
                "手动保存、连续输入和重复开启不重置分钟周期");
            changed=true;At(420_777);
            Need(!changed&&saves.Count==4&&saves.Last()==420_777,"休眠错过多个周期只保存一次");
            changed=true;At(420_777);At(479_999);
            Need(changed&&saves.Count==4,"不补写跳过的周期");
            At(480_000);
            Need(!changed&&saves.Last()==480_000&&reports.Count==4,"唤醒后沿用启动时的周期");

            changed=true;periodic.SetAutoSave813(false);periodic.Changed();
            At(600_000);
            Need(!periodic.AutoSave813&&changed&&saves.Count==5,"关闭后保留编辑，迟到的 Tick 不保存");
            periodic.Flush();periodic.Flush();
            Need(!changed&&saves.Count==6&&saves.Last()==600_000,"关闭时仍可手动保存，干净时不重复写入");
            changed=true;periodic.Changed();At(660_123);periodic.SetAutoSave813(true);
            At(720_122);
            Need(periodic.AutoSave813&&changed&&saves.Count==6,"重新启用等待完整一分钟");
            At(720_123);
            Need(!changed&&saves.Count==7&&saves.Last()==720_123,"重新启用后保存关闭期间的修订");
            changed=true;periodic.Changed();periodic.Dispose();periodic.Dispose();
            At(800_000);periodic.Changed();
            Need(changed&&saves.Count==7,"释放仅停表，丢弃迟到的 Tick");
        }
        var attempts=new List<long>();
        reports.Clear();t=57;changed=true;
        using(var failure=new DeskCheckpoint(()=>changed,()=>{
            attempts.Add(t);
            if(attempts.Count<=2)throw new IOException("注入文件占用",unchecked((int)0x80070020));
            changed=false;
        },reports.Add,()=>t)){
            void At(long ms){t=ms;failure.Tick(null,EventArgs.Empty);}
            At(60_056);At(60_057);
            Need(changed&&failure.StorageFault&&failure.SharedFile&&failure.LastSaveError=="注入文件占用",
                "启动前已有修订，首次失败保留修订与占用信息");
            failure.Changed();At(65_057);At(90_057);At(120_056);
            Need(attempts.SequenceEqual([60_057L]),"失败后不会在一分钟内提前重试");
            At(120_057);
            Need(changed&&attempts.Count==2&&reports.Count==1,"下个周期重试且不重复提示");
            failure.SetAutoSave813(false);At(180_057);At(185_057);
            Need(attempts.Count==2&&failure.StorageFault&&changed,"关闭时禁止重试并保留故障状态");
            failure.SetAutoSave813(true);At(245_056);At(245_057);
            Need(attempts.SequenceEqual([60_057L,120_057L,245_057L]),"重开后按新周期重试");
            Need(!failure.StorageFault&&!failure.SharedFile&&failure.LastSaveError==null,"恢复后清除故障");
            Need(!changed&&reports.Count==2&&reports[0].Contains("失败")&&reports[1].Contains("已自动保存"),
                "连续失败只通知一次，恢复后通知成功");
        }
        int forced=0;
        changed=true;
        using(var close=new DeskCheckpoint(()=>changed,()=>{
            if(++forced==1)throw new UnauthorizedAccessException("注入关闭失败");
            if(forced==3)changed=false;
        },reports.Add,()=>t)){
            close.SetAutoSave813(false);
            try{close.Flush();throw new InvalidOperationException("关闭失败被吞掉");}
            catch(UnauthorizedAccessException){Need(changed&&forced==1&&close.StorageFault,"拒绝访问时保留状态");}
            t+=120_000;close.Tick(null,EventArgs.Empty);
            Need(forced==1,"关闭自动保存时手动失败也不触发重试");
            try{close.Flush();throw new InvalidOperationException("部分成功被误判完成");}
            catch(IOException){Need(changed&&forced==2,"部分成功不得关闭");}
            close.Flush();
            Need(!changed&&forced==3&&!close.StorageFault,"显式刷新绕过延时并清除故障");
        }

        string root=Path.TrimEndingDirectorySeparator(directory);
        if(!Path.IsPathFullyQualified(root)||root!=Path.GetFullPath(root)||
            !root.StartsWith(LabFiles.RunRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new IOException("检查点测试仅限本轮目录");
        if(!Directory.Exists(root)){
            var parent=Path.GetDirectoryName(root)!;
            if(parent!=LabFiles.RunRoot)LabFiles.GuardFolder(parent);
            Directory.CreateDirectory(root);
        }
        LabFiles.GuardFolder(root);
        string storePath=Path.Combine(root,"checkpoint-store");
        if(Path.Exists(storePath))throw new IOException("检查点测试需使用新目录");
        Directory.CreateDirectory(storePath);
        string hash;
        t=0;reports.Clear();
        using(var store=new DeskStore(storePath))
        using(var actual=new DeskCheckpoint(()=>store.HasUnsaved,store.SaveAll,reports.Add,()=>t)){
            var d=store.Open("B");
            hash=d.SourceHash;
            d.Apply(d.View.Key,Op.Add(new Shape(Variant.FlickAuto,24000,0,4)));
            actual.Changed();
            t=500;d.Undo(d.View.Key);actual.Changed();
            Need(!d.View.Dirty&&store.HasUnsaved,"撤销至相同内容仍需保存历史");
            t=59_999;actual.Tick(null,EventArgs.Empty);
            Need(store.HasUnsaved&&reports.Count==0,"未到期保持当前历史");
            t=60_000;actual.Tick(null,EventArgs.Empty);
            Need(!store.HasUnsaved&&reports.Count==1,"持久化撤销历史");
        }
        using(var store=new DeskStore(storePath)){
            var d=store.Open("B");
            Need(!store.HasUnsaved&&d.View.Key.Hash==hash&&d.View.Key.Revision==2&&
                 d.View.UndoCount==0&&d.View.RedoCount==1,"重开后可以重做");
            d.Redo(d.View.Key);
            Need(store.HasUnsaved&&d.View.Items.Last().Reference?.Short.Kind==Variant.FlickAuto,"重做恢复 FLICK A");
        }
        LabFiles.Write(Path.Combine(root,"checkpoint-checks.json"),new{
            verdict="PASS",assertions,simulatedClock=true,intervalMs=IntervalMs,
            pollMs=PollMs,scheduledAndManualMs=saves,retryAttemptsMs=attempts,forced,
            realStoreReopen=true,durableRevision=2,redo=1,origin=hash,production="LOCKED",formalCells=0
        });
    }
}
