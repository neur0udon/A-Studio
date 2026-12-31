using System.Diagnostics;

namespace AStudio;

// The host invokes one phase per process with the same dedicated parent directory.
// No paths in the receipts are used to open files.
internal static class DeskReopen
{
    sealed record Case(string Layout, Shape Auto, Variant Direction)
    {
        internal Shape Directed=>Auto with{Kind=Direction};
    }
    static readonly Case[] Cases=[
        new("B",new(Variant.FlickAuto,24000,1,4),Variant.FlickLeft),
        new("T",new(Variant.FlickAuto,24240,6,4),Variant.FlickRight),
        new("G",new(Variant.FlickAuto,24480,10,4),Variant.FlickLeft)
    ];
    sealed record State(string layout,Guid document,int revision,string hash,int undo,int redo,
        bool dirty,int count,Shape? note,string historySHA256);
    sealed record Receipt(string verdict,string production,int formalCells,int phase,int pid,long startedUtcTicks,
        string? previousSHA256,string action,State[] opened,State[] afterAdd,State[] edited,string firstSave,
        State[] partialSave,State[] saved,State[] verified,Entry[][] journals,int isolationChecks);

    static void Require(bool pass,string message){
        if(!pass)throw new InvalidDataException("DeskReopen: "+message);
    }
    static string HistoryHash(Entry[] entries)=>LabFiles.Digest(JsonSerializer.SerializeToUtf8Bytes(entries,LabFiles.Json));
    static State Capture(Document d){
        var f=d.View;
        return new(f.Layout,f.Key.Document,f.Key.Revision,f.Key.Hash,f.UndoCount,f.RedoCount,
            f.Dirty,f.Items.Length,f.Items.Length==40?f.Items[39].Reference?.Short:null,HistoryHash(d.History()));
    }
    static void Verify(int i, State s, Entry[] journal, int revision, bool dirty){
        var test=Cases[i];
        string hash=LabFiles.SeedHash(test.Layout);
        Require(s.layout==test.Layout&&s.document!=Guid.Empty&&s.revision==revision&&
            s.dirty==dirty&&s.undo==(revision switch{0=>0,1 or 3=>1,_=>2})&&s.redo==(revision==3?1:0),
            test.Layout+" history or save marker");
        Shape? current=revision switch{0=>null,1 or 3=>test.Auto,_=>test.Directed};
        Require(s.count==(current==null?39:40)&&s.note==current,"physical record #39");
        Require(journal.Length==revision&&s.historySHA256==HistoryHash(journal),"journal count or digest");
        for(int k=0;k<revision;k++){
            var e=journal[k];
            string mode=k switch{0 or 1=>"edit",2=>"undo",_=>"redo"};
            Change[] expected=k switch{
                0=>[new(-1,null,test.Auto)],
                1=>[new(39,test.Auto,test.Directed)],
                _=>[]
            };
            Require(e.Revision==k+1&&e.Mode==mode&&e.Before==hash&&e.Before!=e.After&&
                e.Changes.SequenceEqual(expected),"not the planned A then turn sequence");
            hash=e.After;
            if(k>=2)Require(hash==journal[k-2].After,"undo/redo did not recover the exact bytes");
        }
        Require(s.hash==hash,"head digest");
    }
    static Document[] Open(DeskStore store){
        var docs=Cases.Select(test=>store.Open(test.Layout)).ToArray();
        Require(docs.Select(d=>d.View.Key.Document).Distinct().Count()==Cases.Length,"shared document identity");
        for(int i=0;i<docs.Length;i++){
            Require(ReferenceEquals(docs[i],store.Open(Cases[i].Layout))&&
                docs[i].SourceHash==LabFiles.SeedHash(Cases[i].Layout),"wrong cache or source");
        }
        return docs;
    }
    static void VerifyReopened(State[] saved,State[] opened){
        Require(saved.Length==Cases.Length&&opened.Length==Cases.Length,"track count");
        for(int i=0;i<Cases.Length;i++){
            Require(opened[i].document!=saved[i].document&&
                opened[i]==(saved[i] with{document=opened[i].document}),"reopened track "+Cases[i].Layout);
        }
    }
    static string FileAt(string directory,int phase)=>Path.Combine(directory,$"phase-{phase}.json");
    static (Receipt Record,string Digest) Read(string directory,int phase){
        var path=FileAt(directory,phase);
        LabFiles.GuardFile(path);
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        LabFiles.CheckHandle(f);
        Require(f.Length is >0 and <=262144,"receipt size");
        var raw=new byte[(int)f.Length];f.ReadExactly(raw);
        var receipt=JsonSerializer.Deserialize<Receipt>(raw,LabFiles.Json)??throw new InvalidDataException("缺少重开证据");
        Require(raw.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(receipt,LabFiles.Json))&&
            receipt is {verdict:"PASS",production:"LOCKED",formalCells:0}&&receipt.phase==phase,
            "receipt format or scope");
        Require(receipt.pid>0&&receipt.startedUtcTicks>0&&receipt.firstSave==Cases[phase-1].Layout&&
            receipt.isolationChecks==(phase==1?14:8)&&receipt.afterAdd.Length==(phase==1?Cases.Length:0)&&
            receipt.action==(phase switch{1=>"add-A-then-turn",2=>"undo",_=>"redo"}),"receipt metadata");
        VerifyReopened(receipt.saved,receipt.verified);
        for(int i=0;i<Cases.Length;i++){
            var entries=receipt.journals[i];
            int prior=phase==1?0:phase;
            Verify(i,receipt.opened[i],entries[..prior],prior,false);
            Verify(i,receipt.saved[i],entries,phase+1,false);
            if(phase==1){
                Verify(i,receipt.afterAdd[i],entries[..1],1,true);
                Require(receipt.afterAdd[i].document==receipt.opened[i].document,"insertion changed session");
            }
            Require(receipt.opened[i].document==receipt.saved[i].document&&
                receipt.edited[i]==(receipt.saved[i] with{dirty=true})&&
                receipt.partialSave[i]==(receipt.saved[i] with{dirty=i!=phase-1}),"unexpected save state");
        }
        return (receipt,LabFiles.Digest(raw));
    }

    internal static void Run(string directory,int phase){
        if(phase is <1 or >3)throw new ArgumentOutOfRangeException(nameof(phase));
        LabFiles.GuardFolder(directory);
        Require(directory==Path.GetFullPath(directory),"expected canonical run directory");
        var root=Path.Combine(directory,"store");
        for(int k=phase;k<=3;k++)Require(!Path.Exists(FileAt(directory,k)),"phase already present");
        using var process=Process.GetCurrentProcess();
        long start=process.StartTime.ToUniversalTime().Ticks;
        var identities=new HashSet<(int,long)>{(process.Id,start)};
        State[]? prior=null;
        string? link=null;
        for(int k=1;k<phase;k++){
            var (earlier,digest)=Read(directory,k);
            Require(identities.Add((earlier.pid,earlier.startedUtcTicks))&&earlier.previousSHA256==link,
                "phase order, process identity or receipt link");
            if(prior!=null)VerifyReopened(prior,earlier.opened);
            prior=earlier.verified;
            link=digest;
        }
        if(phase==1){
            Require(!Path.Exists(root),"store already exists");
            Directory.CreateDirectory(root);
        }
        LabFiles.GuardFolder(root);
        State[] opened,edited,partialSave,saved,verified;
        var added=new List<State>();
        int checks=0,first=phase-1;
        Entry[][] journals;
        using(var store=new DeskStore(root)){
            var docs=Open(store);
            Require(!store.HasUnsaved,"opened store is dirty");
            State[] All()=>docs.Select(Capture).ToArray();
            opened=All();
            if(prior!=null)VerifyReopened(prior,opened);
            for(int i=0;i<Cases.Length;i++){
                Verify(i,opened[i],docs[i].History(),phase==1?0:phase,false);
            }
            for(int i=0;i<Cases.Length;i++){
                var before=All();
                var test=Cases[i];var doc=docs[i];
                var ui=new Controller(doc);
                void Isolated(){
                    for(int j=0;j<docs.Length;j++){
                        if(i==j)continue;
                        Require(Capture(docs[j])==before[j],"another track changed");
                        checks++;
                    }
                }
                if(phase==1){
                    var direct=ui.Can(doc.View.Key,new(EditKind.Add,test.Auto.Tick,test.Auto.X,test.Auto.Width,test.Direction));
                    Require(!direct.Enabled&&direct.Code=="FLICK_STEPS","unexpected one-step directional insert");
                    ui.Add(test.Auto);
                    var a=Capture(doc);
                    Verify(i,a,doc.History(),1,true);added.Add(a);Isolated();
                    ui.Hit(test.Auto.Tick,test.Auto.X);
                    Require(ui.Selection.Length==1&&ui.Selection[0]==39,"wrong A target");
                    ui.Turn(test.Direction);
                }else if(phase==2)ui.Undo();
                else ui.Redo();
                Require(ui.Selection.IsEmpty&&ui.Preview.IsEmpty,"selection or preview leaked");
                Verify(i,Capture(doc),doc.History(),phase+1,true);Isolated();
            }
            edited=All();
            Require(store.HasUnsaved,"edited store appears clean");
            store.Save(Cases[first].Layout);
            Require(store.HasUnsaved,"one save cleared other tracks");
            partialSave=All();
            for(int i=0;i<Cases.Length;i++){
                Require(partialSave[i]==(edited[i] with{dirty=i!=first}),"save changed a peer");
                if(i!=first)checks++;
            }
            store.SaveAll();
            Require(!store.HasUnsaved,"save all left unsaved work");
            saved=All();
            journals=docs.Select(d=>d.History()).ToArray();
            for(int i=0;i<Cases.Length;i++){
                Require(saved[i]==(edited[i] with{dirty=false}),"save changed history");
                Verify(i,saved[i],journals[i],phase+1,false);
            }
        }
        // The final phase has no subsequent writer, so also rehydrate each
        // phase after releasing all leases, including phase three.
        using(var check=new DeskStore(root)){
            verified=Open(check).Select(Capture).ToArray();
            VerifyReopened(saved,verified);
        }
        var result=new Receipt("PASS","LOCKED",0,phase,process.Id,start,link,
            phase switch{1=>"add-A-then-turn",2=>"undo",_=>"redo"},
            opened,added.ToArray(),edited,Cases[first].Layout,partialSave,saved,verified,journals,checks);
        LabFiles.Write(FileAt(directory,phase),result);
        _=Read(directory,phase);
    }
}
