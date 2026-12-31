namespace AStudio;

internal static class HistoryTrials
{
    static readonly Dictionary<string,string[]> Direct=new(){
        ["B"]=["1a6796adc5bff03411fd9b4f014ec58b4db3a27b4ae399495e17513de8cb51e5",
           "c5f6c83cc88e7fc52a14fbc31cd3a9caa62f2cd6ec91e863efebfb33a5e4274f"],
        ["T"]=["650060edba276e7281f2c916e477d22e22c0841473f94ad64229889800d44ca0",
           "a4bad939d357c3f7520b53347b1932ef18c61693647b964e47c6eaf72280ccad"],
        ["G"]=["a751545eab8370fe5c0b993769b27f1579bf4ccfa77cb9ff5b4a1ab358efa787",
           "a7654c90e84340a4b6333fffa5d198261310f5b145f2832d02da8f8301a9ab39"]
    };
    static void Need(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    internal static void Run(){
        string folder=DeskProgram.Child(DeskProgram.Data,"store",true);
        string exports=DeskProgram.Child(DeskProgram.Data,"history-exports",true);
        List<object> visits=[],denied=[];
        var tracks=new[]{"B","T","G"}.Concat(DeskSeeds.Names).ToArray();
        foreach(bool opened in new[]{false,true}){
            using var store=new DeskStore(folder);
            foreach(string k in tracks){
                var doc=store.Open(k);var u=new Controller(doc);
                int start=k.Length==1?39:40;
                void Record(string step){
                    if(!opened)store.Save(k);
                    var v=doc.View;var size=v.Ledger;
                    var output=DeskExports.Save(doc,exports);
                    var info=new FileInfo(Path.ChangeExtension(output,".journal.json"));
                    Need(!v.Dirty&&info.Length==size.Receipt,"receipt size "+k+" "+step+" "+info.Length+"/"+size.Receipt);
                    visits.Add(new{k,step,revision=v.Key.Revision,hash=v.Key.Hash,undo=v.UndoCount,redo=v.RedoCount,
                        compact=size.Compact,pretty=size.Receipt,file=Path.GetFileName(output),document=v.Key.Document});
                }
                void Reject(string why,string expected,Action act){
                    var v=doc.View;
                    try{act();}catch(ChartEditException e)when(e.Code==expected){
                        Need(ReferenceEquals(v,doc.View)&&doc.History().Length==v.Key.Revision,why);
                        denied.Add(new{k,why,expected,revision=v.Key.Revision});return;
                    }
                    throw new InvalidDataException("unexpected acceptance "+k+" "+why);
                }
                Shape left=new(Variant.FlickLeft,18600,0,1),right=left with{Kind=Variant.FlickRight};
                if(opened){
                    Need(doc.View is {UndoCount:4,RedoCount:1}&&doc.View.Key.Revision==8,"reopen history "+k);
                    u.Redo();store.Save(k);Record("redoAfterOpen");
                    continue;
                }
                Record("initial");
                foreach(var n in new[]{left,right}){
                    Reject("brush"+n.Kind,"FLICK_STEPS",()=>u.Add(n));
                    Reject("apply"+n.Kind,"FLICK_SOURCE",()=>doc.Apply(doc.View.Key,Op.Add(n)));
                    if(Direct.TryGetValue(k,out var hashes)){
                        string hash=hashes[n.Kind==Variant.FlickLeft?0:1];
                        Reject("replay"+n.Kind,"FLICK_SOURCE",()=>doc.Replay(new(1,doc.SourceHash,hash,"edit",[new(-1,null,n)])));
                    }
                }
                u.Add(left with{Kind=Variant.FlickAuto});Record("auto");
                u.Select(start);
                doc.InjectPublication(true);
                try{Reject("failedTurn","INJECTED_VIEW",()=>u.Turn(Variant.FlickLeft));}
                finally{doc.InjectPublication(false);}
                Reject("failedSource","FLICK_SOURCE",()=>doc.Apply(doc.View.Key,Op.Add(left with{X=1})));
                u.Turn(Variant.FlickLeft);Record("turn");
                u.Select(start);u.Copy();u.Undo();Record("undo");
                Reject("width","FLICK_SOURCE",()=>doc.Apply(doc.View.Key,Op.Add(left with{X=1,Width=2})));
                Reject("side","FLICK_SOURCE",()=>doc.Apply(doc.View.Key,Op.Add(right with{X=1})));
                u.Paste(18600,1);Record("pasteAfterUndo");
                u.Select(start+1);u.Mirror();Record("mirror");
                u.Select(start+1);u.Copy();u.Delete();Record("delete");
                u.Paste(18600,4);Record("pasteAfterDelete");
                u.Undo();Record("undoBeforeOpen");
            }
            Need(!store.HasUnsaved,"unsaved");
        }
        LabFiles.Write(Path.Combine(DeskProgram.Results,"history.json"),new{verdict="PASS",production="LOCKED",
            formalCells=0,phaseB=false,merge=false,visits,denied});
    }
}
