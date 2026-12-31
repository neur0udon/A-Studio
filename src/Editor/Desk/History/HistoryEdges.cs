namespace AStudio;

// Command-line only. A new portable copy and a new data/store are mandatory.
internal static class HistoryEdges
{
    static void Need(bool ok,string error){if(!ok)throw new InvalidDataException(error);}
    static void Reject(Action action,string code){
        try{action();}
        catch(ChartEditException e)when(e.Code==code){return;}
        throw new InvalidDataException("expected "+code);
    }
    static readonly string[] Keys=["B","T11-E","G10-E"];
    static void StopCheck(Document d){
        var router=new InputRouter(d);var before=d.View;
        Need(before.UndoCount>0,"undo stack");
        foreach(bool undo in new[]{true,false}){
            if(!undo&&before.RedoCount==0)continue;
            string id=undo?"history.undo":"history.redo";
            Need(router.Status(before.Key,id) is {Enabled:false,Code:"HISTORY_FULL"}&&!router.Button(before.Key,id),"button");
            if(undo){
                Reject(router.Control.Undo,"HISTORY_FULL");
                Reject(()=>d.Undo(before.Key),"HISTORY_FULL");
            }else{
                Reject(router.Control.Redo,"HISTORY_FULL");
                Reject(()=>d.Redo(before.Key),"HISTORY_FULL");
            }
        }
        Need(ReferenceEquals(before,d.View)&&d.History().Length==before.Key.Revision&&
             LabFiles.Digest(d.Snapshot(before.Key))==before.Key.Hash,"refused history changed");
    }
    static void RunOne(string area,string storePath,string k,List<object> trials){
        string noParts=DeskProgram.Child(area,"blocked-"+k,true);
        int at;long receipt;string hash;int count;
        using(var work=new DeskStore(storePath)){
            var d=work.Open(k);var u=new Controller(d);
            BudgetTrial.Populate(d,u);
            for(int i=36;i<406;i++){
                long t=i%2==0?27000:27120;
                u.Box(t,t+3840,0,16);
                u.Move(i%2==0?120:-120,0);
            }
            work.Save(k);
            var router=new InputRouter(d);
            for(int i=0;;i++){
                Need(i<100,"no stop");
                var f=d.View;string id=i%2==0?"history.undo":"history.redo";
                var a=router.Status(f.Key,id);
                if(!a.Enabled){Need(a.Code=="HISTORY_FULL","wrong rejection");break;}
                Need(router.Button(f.Key,id)&&d.View.Key.Revision==407+i,"walk mismatch");
            }
            StopCheck(d);
            var stop=d.View;
            at=stop.Key.Revision;receipt=stop.Ledger.Receipt;hash=stop.Key.Hash;count=stop.UndoCount;
            Need(at>408&&stop.Ledger.Available<260&&stop.Ledger.CanExport(false),"capacity");
            work.Save(k);
            var chart=DeskExports.Save(d,DeskProgram.Child(area,"limit-"+k,true));
            Need(new FileInfo(Path.ChangeExtension(chart,".journal.json")).Length==receipt,"last allowed bytes");
        }
        using(var work=new DeskStore(storePath)){
            var d=work.Open(k);var f=d.View;
            Need(f.Key.Revision==at&&f.Key.Hash==hash&&f.UndoCount==count&&!work.HasUnsaved,"reopen stop");
            StopCheck(d);
            // Simulate an older complete ledger whose compact archive fit yet its indented export didn't.
            var entries=d.History();
            for(int i=0;i<2;i++){
                var current=d.View;bool undo=current.Key.Revision%2==0;
                string goal=entries[undo?404:405].After;
                d.Replay(new(current.Key.Revision+1,current.Key.Hash,goal,undo?"undo":"redo",[]));
            }
            Need(!d.View.Ledger.CanExport(d.View.Dirty),"large history");
            Reject(()=>DeskExports.Save(d,noParts),"EXPORT");
            work.Save(k);
        }
        using(var work=new DeskStore(storePath)){
            var d=work.Open(k);var f=d.View;
            Need(!work.HasUnsaved&&f.Key.Revision==at+2&&f.Key.Hash==hash&&f.UndoCount==count,"legacy reopen");
            StopCheck(d);
            Reject(()=>DeskExports.Save(d,noParts),"EXPORT");
            Need(!Directory.EnumerateFileSystemEntries(noParts).Any(),"export debris");
            trials.Add(new{k,at,receipt,hash,undo=count,redo=f.RedoCount,legacy=f.Key.Revision,
                           legacyBytes=f.Ledger.Receipt,compact=f.Ledger.Compact});
        }
    }
    static void Bare(string folder,string layout,List<object> rows){
        var d=new Document(LabFiles.Source(layout));var u=new Controller(d);
        var editable=d.View.Items.Where(n=>n.Reference!=null).Select(n=>n.Index).ToArray();
        Need(editable.Length==3,"independent notes");
        u.Select(editable);u.Delete();
        for(int i=1;i<=3;i++){
            var f=d.View;
            var path=DeskExports.Save(d,folder);
            var data=File.ReadAllBytes(path);var receipt=File.ReadAllBytes(Path.ChangeExtension(path,".journal.json"));
            using var json=JsonDocument.Parse(receipt);var r=json.RootElement;
            int shortRows=i==2?3:0;
            string detected=shortRows==0&&layout!="B"?"V2":layout;
            Need(new Document(data).View.Layout==detected&&f.Layout==layout&&f.ShortRows==shortRows&&
                 r.GetProperty("shortRows").GetInt32()==shortRows&&r.GetProperty("detectedLayout").GetString()==detected&&
                 f.Ledger.ExportBytes(f.Dirty)==receipt.Length,"columns "+layout);
            rows.Add(new{layout,detected,shortRows,revision=i,bytes=receipt.Length,chart=Path.GetFileName(path)});
            if(i==1)u.Undo();
            if(i==2)u.Redo();
        }
    }
    internal static void Run(){
        var area=DeskProgram.Child(DeskProgram.Data,"edges",true);
        var root=DeskProgram.Child(DeskProgram.Data,"store",true);
        var bare=DeskProgram.Child(area,"bare",true);
        List<object> trials=[],rows=[];
        foreach(string k in new[]{"B","T","G"})Bare(bare,k,rows);
        foreach(string k in Keys)RunOne(area,root,k,trials);
        LabFiles.Write(Path.Combine(DeskProgram.Results,"edges.json"),new{verdict="PASS",production="LOCKED",
            formalCells=0,merge=false,phaseB=false,trials,rows});
    }
}
