namespace AStudio;

internal sealed partial class DeskStore
{
    internal static void Test(string directory){
        LabFiles.GuardFolder(directory);
        if(Directory.EnumerateFileSystemEntries(directory).Any())throw new IOException("存储自测需要独立空目录");
        string Child(string name)=>Directory.CreateDirectory(Path.Combine(directory,name)).FullName;
        string[] layouts=["B","T","G"];
        var checks=new List<string>();
        void Need(bool ok,string label){
            if(!ok)throw new InvalidDataException("DeskStore "+label);
            checks.Add(label);
        }
        void Reject(Action run,string label,string? code=null){
            try{run();}
            catch(ChartEditException e)when(e.Code==code){checks.Add(label);return;}
            catch(IOException)when(code==null){checks.Add(label);return;}
            throw new InvalidDataException("DeskStore expected rejection: "+label);
        }
        static void Put(Document d,int i){
            d.Apply(d.View.Key,Op.Add(new(Variant.FlickAuto,24000L+i*960L,2+i%9,4)));
        }

        string main=Child("main");
        var previous=new Dictionary<string,Frame>(StringComparer.Ordinal);
        const int rounds=10;
        for(int i=0;i<=rounds;i++){
            using var s=new DeskStore(main);
            if(i==0){
                Need(!s.HasUnsaved&&!Directory.EnumerateDirectories(main).Any(),"no eager tracks");
                Reject(()=>{using var busy=new DeskStore(main);},"desk already open");
                Reject(()=>s.Open("../B"),"no directory as layout","FORMAT");
                Reject(()=>s.Save("B"),"cannot save unopened track","NOT_OPEN");
                s.SaveAll();
                Need(!Directory.EnumerateDirectories(main).Any(),"clean save does not create tracks");
            }
            foreach(var layout in layouts){
                var d=s.Open(layout);var initial=d.View;
                Need(d==s.Open(layout)&&initial.Layout==layout&&!initial.Dirty,$"{i}.{layout} cached and clean");
                if(i!=0){
                    var last=previous[layout];
                    Need(initial.Key.Document!=last.Key.Document&&initial.Key.Hash==last.Key.Hash&&
                        initial.Key.Revision==last.Key.Revision&&initial.RedoCount==1&&
                        initial.UndoCount==last.UndoCount,$"{i}.{layout} history survives close");
                    d.Redo(d.View.Key);
                    Need(d.View.Items[^1].Reference!.Short.Kind==((i-1)%2==0?Variant.FlickLeft:Variant.FlickRight),
                        $"{i}.{layout} exact direction after redo");
                    if(i==rounds){
                        d.Undo(d.View.Key);
                        Need(!d.View.Dirty&&s.HasUnsaved,$"{i}.{layout} identical bytes still carry a new revision");
                        continue;
                    }
                }
                Put(d,i);
                var r=d.View.Items[^1].Reference!;
                var kind=i%2==0?Variant.FlickLeft:Variant.FlickRight;
                d.Apply(d.View.Key,Op.Edit(r,r.Short with{Kind=kind}));
                d.Undo(d.View.Key);
                Need(d.View.RedoCount==1&&s.HasUnsaved,$"{i}.{layout} unsaved direction history");
            }
            if(i==0){
                s.Save("B");
                Need(!s.Open("B").View.Dirty&&s.Open("T").View.Dirty&&s.Open("G").View.Dirty&&s.HasUnsaved,
                    "single-save isolation");
            }
            s.SaveAll();
            Need(!s.HasUnsaved,$"{i} full flush");
            var counts=layouts.Select(k=>s.opened[k].Vault.CommitFile).ToArray();
            s.SaveAll();
            Need(counts.SequenceEqual(layouts.Select(k=>s.opened[k].Vault.CommitFile)),$"{i} clean flush no duplicates");
            foreach(string layout in layouts)previous[layout]=s.Open(layout).View;
        }
        using(var s=new DeskStore(main)){
            foreach(string k in layouts){
                var saved=s.Open(k).View;var prior=previous[k];
                Need(saved.Key.Revision==prior.Key.Revision&&saved.Key.Hash==prior.Key.Hash&&
                    saved.UndoCount==prior.UndoCount&&saved.RedoCount==1&&saved.Key.Document!=prior.Key.Document,
                    k+" final identical bytes and redo restored");
            }
        }

        string failures=Child("interrupt");
        using(var s=new DeskStore(failures)){
            foreach(string k in layouts)Put(s.Open(k),1);
            var mid=s.opened["G"].Vault;
            mid.Inject=(when,_)=>{if(when=="before-commit")throw new IOException("simulated store interruption");};
            try{
                try{s.SaveAll();throw new InvalidDataException("中断测试没有触发");}
                catch(IOException e){
                    Need(e.Message.Contains("已提交 B")&&e.Message.Contains("待重试 G、T"),"exact partial completion report");
                }
                Need(!s.Open("B").View.Dirty&&mid.Doc.View.Dirty&&s.Open("T").View.Dirty&&
                    mid.DurableRevision==0&&s.HasUnsaved,"failed and pending tracks remain unsaved");
            }finally{mid.Inject=null;}
            s.SaveAll();
            Need(!s.HasUnsaved&&layouts.All(k=>s.opened[k].Vault.DurableRevision==1),"explicit retry publishes missing commits");
        }
        using(var s=new DeskStore(failures)){
            Need(layouts.All(k=>s.Open(k).View.UndoCount==1)&&!s.HasUnsaved,"retry survives restart");
            Put(s.Open("B"),2);
        }
        using(var s=new DeskStore(failures)){
            Need(s.Open("B").View.Key.Revision==1&&!s.HasUnsaved,"dispose does not publish");
        }
        LabFiles.Write(Path.Combine(directory,"store-checks.json"),new{
            count=checks.Count,checks,rounds,final=previous.Select(p=>new{layout=p.Key,revision=p.Value.Key.Revision,
                hash=p.Value.Key.Hash,p.Value.UndoCount,p.Value.RedoCount}),
            control="interrupt/track-G contains uncommitted staging artifacts",production="LOCKED",formalCells=0
        });
    }
}
