using System.Diagnostics;
namespace AStudio;

internal static class PatternTrials {
    static void Need(bool value,string why){if(!value)throw new InvalidDataException("repeats: "+why);}
    internal static void Run(string folder,int phase){
        string Log(int n)=>Path.Combine(folder,"phase-"+n+".json");
        Need(!File.Exists(Log(phase))&&(phase==1||File.Exists(Log(phase-1))),"order");
        string? previous=phase==1?null:LabFiles.Digest(File.ReadAllBytes(Log(phase-1)));
        string storePath=DeskProgram.Child(folder,"store",phase==1);
        string pairs=DeskProgram.Child(folder,"pairs",phase==1);
        var traces=new List<object>();
        using var store=new DeskStore(storePath);
        foreach(string key in new string[]{"B","T","G"}.Concat(DeskSeeds.Names)){
            var doc=store.Open(key);var c=new Controller(doc);
            int m=key.Length==1?39:40;
            void Record(string name,int revision){
                store.Save(key);var v=doc.View;
                Need(v.Key.Revision==revision&&!v.Dirty&&v.Key.Hash==LabFiles.Digest(doc.Snapshot(v.Key)),key+name);
                string path=DeskExports.Save(doc,DeskProgram.Child(pairs,name));
                var log=Path.ChangeExtension(path,".journal.json");
                Need(new FileInfo(log).Length==v.Ledger.Receipt&&File.ReadAllBytes(path).AsSpan().SequenceEqual(doc.Snapshot(v.Key)),"receipt");
                traces.Add(new{key,name,r=revision,v.Key.Hash,v.Key.Document,v.UndoCount,v.RedoCount,bytes=v.Ledger.Receipt,chart=Path.GetFileName(path)});
            }
            if(phase==1){
                c.Add(new(Variant.FlickAuto,19269,0,2));c.Select(m);c.Turn(Variant.FlickLeft);
                c.Add(new(Variant.ExUp,19269,2,2));c.Add(new(Variant.Damage,19269,4,1));
                c.Add(new(Variant.FlickAuto,19276,6,1));c.Select(m+3);c.Turn(Variant.FlickRight);
                Record("base",6);
                c.Select(m+3,m,m+2,m+1);
                var frame=doc.View;var size=doc.Meter;
                var plan=c.PlanPattern(frame.Key,new(7,1,1,7));
                Need(plan.Rows.Length==28&&plan.Last==19756&&plan.First==19337&&ReferenceEquals(frame,doc.View)
                    &&size==doc.Meter&&doc.History().Length==6,"pure preview "+plan.First+"-"+plan.Last);
                var estimate=frame.Ledger.CheckGroup(frame,plan.Rows);
                c.ConfirmPattern(plan);
                Need(doc.View.Ledger.Receipt==estimate.Receipt&&doc.View.Ledger.Compact==estimate.Compact,"size projection");
                Need(c.Selection.IsEmpty&&c.Pattern==null&&doc.View.Items.Length==m+32&&doc.View.UndoCount==7&&
                    doc.History()[6].Changes.Length==28,"atomic repeat");
                Record("repeat",7);
            }else if(phase==2){
                Need(doc.View.Key.Revision==7&&doc.View.UndoCount==7,"reopened repeat");c.Undo();
                Need(doc.View.Items.Length==m+4&&doc.View.RedoCount==1,"undo group");
                Record("undo",8);
            }else if(phase==3){
                Need(doc.View.Key.Revision==8&&doc.View.RedoCount==1,"reopened undo");
                c.Redo();Need(doc.View.Items.Length==m+32&&doc.View.UndoCount==7,"redo group");Record("redo",9);
            }else{
                Need(doc.View.Key.Revision==9&&doc.View.Items.Length==m+32&&doc.View.RedoCount==0,"reopened redo");
                Record("read",9);
            }
        }
        Need(!store.HasUnsaved,"store");
        LabFiles.Write(Log(phase),new{verdict="PASS",production="LOCKED",formalCells=0,merge=false,phaseB=false,
            phase,pid=Environment.ProcessId,start=Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks,previous,traces});
    }

    internal static void Edges(){
        var rejected=new List<object>();
        int clocks=0,operations=0;
        MeterSegment[] m=[new(0,0,4,4)];
        Need(RepeatGrid.Offsets(m,0,new(3,1,0,7)).SequenceEqual(new long[]{69,137,206}),"sevenths");
        Need(RepeatGrid.Offsets([new(0,0,3,8),new(1,720,4,4)],686,new(3,1,0,7)).SequenceEqual(new long[]{34,103,171}),"new signature");
        Need(RepeatGrid.Offsets(m,0,new(6,1,0,7)).Select(x=>x+35).Take(3).SequenceEqual(new long[]{104,172,241}),"phase");
        Need(RepeatGrid.Offsets(m,9,new(2,3,0,0)).SequenceEqual(new long[]{3,6}),"free ticks");
        foreach(var div in new int[]{1,2,3,4,5,6,7,8,12,16,24,32,48}){
            for(int k=0;k<100;k++){
                long Tick(int i)=>(2L*i*480+div)/(2*div);
                var shifts=RepeatGrid.Offsets(m,Tick(k),new(64,1,0,div));
                for(int j=0;j<64;j++){Need(Tick(k)+shifts[j]==Tick(k+j+1),"lattice");clocks++;}
            }
        }
        foreach(string layout in new[]{"B","T","G","T11-E","G10-F"}){
            var d=new Document(DeskSeeds.Open(layout));var u=new Controller(d);int first=d.View.Items.Length;
            void Reject(string label,string reason,Action action){
                var v=d.View;var b=d.Snapshot(v.Key);int count=d.History().Length;
                try{action();}
                catch(ChartEditException e)when(e.Code==reason){
                    Need(ReferenceEquals(v,d.View)&&b.AsSpan().SequenceEqual(d.Snapshot(d.View.Key))&&count==d.History().Length,label);
                    rejected.Add(new{layout,label,reason});return;
                }
                throw new InvalidDataException("expected "+reason+" "+label);
            }
            RepeatDraft Make(int count=2,int gap=1,int lane=0,int div=4)=>u.PlanPattern(d.View.Key,new(count,gap,lane,div));
            Reject("empty","EMPTY",()=>Make());
            u.Select(0);Reject("protected","PROTECTED",()=>Make());
            var oldN=d.View.Items.First(i=>i.Reference?.Short.Kind==Variant.Flick);
            u.Select(oldN.Index);Reject("N","N_CREATE",()=>Make());
            u.Add(new(Variant.ExUp,24000,2,2));u.Select(first);u.Copy();
            var a=Make(2,0,2);
            Need(a.Rows.Select(v=>v.After!.X).SequenceEqual(new[]{4,6}),"touching");
            Reject("late left","BOUNDS",()=>Make(2,0,-2));
            Reject("lost after failure","STALE",()=>u.ConfirmPattern(a));
            Reject("late right","BOUNDS",()=>Make(2,0,7));
            Reject("zero","NO_CHANGE",()=>Make(2,0,0));
            Reject("negative","GRID",()=>Make(2,-1,1));
            Reject("count","GROUP_SIZE",()=>Make(65));
            a=Make();var revised=Make(3);Reject("replaced","STALE",()=>u.ConfirmPattern(a));
            Reject("replaced cleared","STALE",()=>u.ConfirmPattern(revised));
            a=Make();u.Select(first);Reject("reselected","STALE",()=>u.ConfirmPattern(a));
            a=Make();u.Context(EditMode.Unfocused);Reject("focus","STALE",()=>u.ConfirmPattern(a));
            Reject("inactive","FOCUS",()=>Make());u.Context(EditMode.Canvas);
            a=Make();u.Cancel();Reject("escape","STALE",()=>u.ConfirmPattern(a));
            a=Make();d.InjectPublication(true);
            try{Reject("publish","INJECTED_VIEW",()=>u.ConfirmPattern(a));}finally{d.InjectPublication(false);}
            Reject("reuse","STALE",()=>u.ConfirmPattern(a));
            a=Make();new Controller(d).Add(new(Variant.Damage,24240,3,1));
            Reject("new revision","STALE",()=>u.ConfirmPattern(a));u.Select(first);
            Reject("last copy conflict","LANE_OVERLAP",()=>Make());
            u.Paste(25000,5);Need(d.View.Items[^1].Reference!.Short==new Shape(Variant.ExUp,25000,5,2),"clipboard retained");
            u.Add(new(Variant.Damage,24000,4,2));u.Select(first,first+3);
            Reject("source overlap","LANE_OVERLAP",()=>Make(2,0,2));
            u.Select(first);u.ConfirmPattern(Make(1,0,-2));u.Undo();u.Redo();
            u.Add(new(Variant.Damage,1_000_000_000,9,1));u.Select(d.View.Items.Length-1);
            Reject("limit","GRID",()=>Make());
            u.Add(new(Variant.ExUp,30000,0,1));u.Add(new(Variant.ExUp,30120,0,1));
            u.Select(d.View.Items.Length-2,d.View.Items.Length-1);
            Reject("two copies clash","LANE_OVERLAP",()=>Make(2,1,0));
            u.Add(new(Variant.ExLeft,32000,0,1));u.Select(d.View.Items.Length-1);
            var ticket=Make(15,0,1);var before=d.View.Key.Hash;
            u.ConfirmPattern(ticket);u.Box(32000,32001,0,16);
            Need(u.Selection.Length==16,"16 lanes");u.Undo();Need(d.View.Key.Hash==before,"undo 15");u.Redo();
            for(int i=0;i<9;i++)u.Add(new(Variant.Damage,48000,i,1));
            u.Box(48000,48001,0,16);Reject("more than 512","GROUP_SIZE",()=>Make(64));
            u.Box(48000,48001,0,8);ticket=Make(64);
            var prefix=d.View;var budget=prefix.Ledger.CheckGroup(prefix,ticket.Rows);
            var extra=LedgerSize.Limit-budget.Receipt;
            var tight=prefix.Ledger with{PrettyBody=prefix.Ledger.PrettyBody+extra};
            Reject("no undo room","HISTORY_FULL",()=>tight.CheckGroup(prefix,ticket.Rows));
            u.ConfirmPattern(ticket);Need(d.View.Items.Length==prefix.Items.Length+512&&d.View.Ledger.Receipt==budget.Receipt,"512");
            u.Undo();Need(d.View.Key.Hash==prefix.Key.Hash,"undo 512");u.Redo();
            operations+=d.View.Key.Revision;
            var z=new Document(DeskSeeds.Open(layout));var r=new Controller(z);
            var guard=z.View.Items.First(t=>t.Reference==null&&t.Tick>=480);
            r.Add(new(Variant.ExUp,36000,2,1));r.Add(new(Variant.FlickAuto,36035,3,1));
            r.Box(36000,36036,0,16);
            var batch=r.PlanPattern(z.View.Key,new(3,1,0,7));
            Need(batch.Rows.Select(c=>c.After!.Tick-36000).SequenceEqual(new long[]{69,104,137,172,206,241}),"off-grid follow");
            r.ConfirmPattern(batch);
            var src=guard.Tick-1;
            r.Add(new(Variant.Damage,src,guard.X,1));r.Select(z.View.Items.Length-1);
            var original=z.View;
            try{r.PlanPattern(original.Key,new(1,1,0,0));throw new InvalidDataException("protected target");}
            catch(ChartEditException ex)when(ex.Code=="LANE_OVERLAP"){
                Need(ReferenceEquals(z.View,original)&&r.Pattern==null,"guard conflict");
                rejected.Add(new{layout,label="destination protected",reason=ex.Code});
            }
        }
        LabFiles.Write(Path.Combine(DeskProgram.Results,"pattern-edges.json"),new{
            verdict="PASS",production="LOCKED",formalCells=0,merge=false,phaseB=false,clocks,operations,rejected});
    }
}
