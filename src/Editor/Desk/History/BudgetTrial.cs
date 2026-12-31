namespace AStudio;

internal static class BudgetTrial
{
    static void Need(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    internal static void Populate(Document d,Controller u){
        Variant[] kinds=[Variant.FlickAuto,Variant.ExUp,Variant.Damage];
        var notes=Enumerable.Range(0,512).Select(i=>Op.Add(new(kinds[i%3],24000L+i/16*120L,i%16,1))).ToArray();
        void Box(long first){
            u.Box(first,first+3840,0,16);
            Need(u.Selection.Length==512,"group");
        }
        d.Apply(d.View.Key,notes);
        u.Add(new(Variant.ExUp,27840,15,1));u.Undo();
        Box(24000);u.Move(120,0);u.Undo();u.Redo();
        Box(24120);u.Mirror();u.Undo();
        Box(24120);u.Delete();u.Undo();u.Redo();u.Undo();
        for(int j=0;j<24;j++){Box(24120+j*120L);u.Move(120,0);}
        Need(d.View.Key.Revision==36,"base");
    }
    internal static void Run(string k){
        Need(k is "B" or "T11-E" or "G10-E","fixed layouts only");
        string area=DeskProgram.Child(DeskProgram.Data,"budget-"+k,true);
        string work=DeskProgram.Child(area,"store",true),exports=DeskProgram.Child(area,"exports",true);
        int r;string hash;int undo;
        using(var store=new DeskStore(work)){
            var d=store.Open(k);var u=new Controller(d);
            Populate(d,u);
            void Box(long first){
                u.Box(first,first+3840,0,16);
                Need(u.Selection.Length==512,"group");
            }
            var trace=new List<object>();
            bool warned=false;
            while(true){
                var v=d.View;r=v.Key.Revision;hash=v.Key.Hash;undo=v.UndoCount;
                Need(r<1500&&v.Ledger.Receipt<=LedgerSize.Limit&&v.Ledger.Compact<=LedgerSize.Limit,"capacity");
                trace.Add(new{revision=r,bytes=v.Ledger.Receipt,compact=v.Ledger.Compact,hash});
                warned|=v.Ledger.NearLimit;
                bool up=r%2==0;Box(up?27000:27120);
                try{u.Move(up?120:-120,0);}
                catch(ChartEditException e)when(e.Code=="HISTORY_FULL"){
                    Need(ReferenceEquals(v,d.View)&&d.History().Length==r&&u.Selection.Length==512&&
                         LabFiles.Digest(d.Snapshot(v.Key))==hash&&warned,"atomic");
                    break;
                }
            }
            store.Save(k);
            Need(!store.HasUnsaved,"save after refusal");
            string output=DeskExports.Save(d,exports);
            long length=new FileInfo(Path.ChangeExtension(output,".journal.json")).Length;
            var journal=Directory.GetFiles(Path.Combine(work,"track-"+k),"v00000002-*.journal.json").Single();
            Need(length==d.View.Ledger.Receipt&&new FileInfo(journal).Length==d.View.Ledger.Compact,"actual sizes");
            LabFiles.Write(Path.Combine(area,"limit.json"),new{layout=k,trace,blocked=r+1,revision=r,hash,undo,
                length,file=Path.GetFileName(output),compact=d.View.Ledger.Compact,capacity=LedgerSize.Limit});
        }
        using var reopened=new DeskStore(work);
        var live=reopened.Open(k);
        Need(!reopened.HasUnsaved&&live.View.Key.Revision==r&&live.View.Key.Hash==hash&&live.View.UndoCount==undo,"reopen");
        var before=live.View;
        var control=new Controller(live);
        control.Undo();control.Redo();
        Need(live.View.Key.Hash==hash&&live.View.Key.Revision==r+2&&!live.View.Dirty&&reopened.HasUnsaved,"continued history");
        reopened.Save(k);
        Need(!reopened.HasUnsaved,"history durable");
        LabFiles.Write(Path.Combine(DeskProgram.Results,"budget-"+k+".json"),new{verdict="PASS",layout=k,
            production="LOCKED",formalCells=0,phaseB=false,merge=false,revision=r,hash,undo,
            receipt=before.Ledger.Receipt,afterUndoRedo=live.View.Ledger.Receipt,continued=r+2});
    }
}
