using System.Diagnostics;
namespace AStudio;

internal static class AlignTrials {
    static void Need(bool value,string why){if(!value)throw new InvalidDataException("alignment: "+why);}
    static RepeatSpec Spec(TimingMode mode,int strength=100,int grid=4)=>new(1,0,0,grid,mode,strength);
    static readonly TimingMode Each=TimingMode.ByTick,Group=TimingMode.WholeGroup;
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
            void Align(TimingMode mode,int percent,long[] expected){
                c.Select(m+4,m+3,m+2,m+1,m);var v=doc.View;var size=doc.Meter;
                var preview=c.PlanPattern(v.Key,Spec(mode,percent));
                Need(ReferenceEquals(v,doc.View)&&size==doc.Meter&&preview.Rows.Length==(mode==Each?4:5),"no-op exclusion");
                var cost=v.Ledger.CheckGroup(v,preview.Rows);
                c.ConfirmPattern(preview);
                var after=doc.View;
                Need(after.Items.Skip(m).Select(i=>i.Tick).SequenceEqual(expected),"snap "+key);
                Need(after.Key.Revision==v.Key.Revision+1&&after.UndoCount==v.UndoCount+1&&after.RedoCount==0,"atomic");
                Need(cost.Receipt==after.Ledger.Receipt&&cost.Compact==after.Ledger.Compact,"charge");
                Need(doc.History()[^1].Changes.SequenceEqual(preview.Rows)&&c.Pattern==null&&c.Selection.IsEmpty,"exact preview");
            }
            switch(phase){
                case 1:
                    c.Add(new(Variant.FlickAuto,19209,0,2));c.Select(m);c.Turn(Variant.FlickLeft);
                    c.Add(new(Variant.ExUp,19209,2,2));c.Add(new(Variant.Damage,19242,4,2));
                    c.Add(new(Variant.FlickAuto,19250,7,1));c.Select(m+3);c.Turn(Variant.FlickRight);
                    c.Add(new(Variant.ExUp,19320,8,2));Record("base",7);
                    Align(Group,100,[19200,19200,19233,19241,19311]);Record("whole",8);break;
                case 2:
                    c.Undo();Record("return",9);
                    Align(Each,50,[19204,19204,19221,19225,19320]);Record("soft",10);
                    c.Undo();Record("reset",11);
                    Align(Each,100,[19200,19200,19200,19200,19320]);Record("straight",12);break;
                case 3:
                    c.Undo();Record("undo",13);
                    c.Redo();Record("redo",14);
                    c.Box(19200,19201,0,16);Need(c.Selection.Length==4,"chord");
                    c.ConfirmPattern(c.PlanPattern(doc.View.Key,new(3,1,0,4)));Record("extended",15);
                    c.Undo();Record("retract",16);break;
                case 4:
                    Need(doc.View.RedoCount==1,"redo pending");
                    c.Redo();Record("restore",17);break;
                case 5:
                    Need(doc.View.Items.Length==m+17&&doc.View.RedoCount==0,"reopen");
                    c.Box(19320,19321,0,16);Need(c.Selection.Length==5,"touching existing");
                    Record("read",17);break;
            }
        }
        Need(!store.HasUnsaved,"store");
        LabFiles.Write(Log(phase),new{verdict="PASS",production="LOCKED",formalCells=0,merge=false,phaseB=false,
            phase,pid=Environment.ProcessId,start=Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks,previous,traces});
    }
    internal static void Edges(){
        var refused=new List<object>();int snaps=0,groups=0;
        foreach(var key in new[]{"B","T","G","T11-E","T10-F","G10-D"}){
            var doc=new Document(DeskSeeds.Open(key));var ui=new Controller(doc);
            RepeatDraft EachNow(int percent=100,int grid=4)=>ui.PlanPattern(doc.View.Key,Spec(Each,percent,grid));
            void Deny(string id,string code,Action action){
                var v=doc.View;var b=doc.Snapshot(v.Key);int count=doc.History().Length;
                try{action();}catch(ChartEditException e)when(e.Code==code){
                    Need(v==doc.View&&b.AsSpan().SequenceEqual(doc.Snapshot(doc.View.Key))&&count==doc.History().Length,id);
                    refused.Add(new{key,id,code});return;
                }
                throw new InvalidDataException("expected rejection "+id);
            }
            int start=doc.View.Items.Length;
            int stationary=doc.View.Items.First(t=>t.Reference==null&&t.Tick>=480).Index;
            var guard=doc.View.Items[stationary];
            var n=doc.View.Items.First(t=>t.Reference?.Short.Kind==Variant.Flick);
            ui.Add(new(Variant.ExUp,24010,1,2));ui.Select(start);ui.Copy();
            Deny("free","GRID",()=>EachNow(100,0));
            Deny("strength","OPTIONS",()=>EachNow(20));
            ui.Select(start,n.Index);Deny("N","N_EXISTING",()=>EachNow());
            ui.Select(start,stationary);Deny("guard","PROTECTED",()=>EachNow());
            ui.Add(new(Variant.ExUp,24019,2,2));ui.Box(24000,24120,0,16);
            Deny("two moving","LANE_OVERLAP",()=>EachNow());
            ui.Select(start+1);ui.Move(-19,0);ui.Box(24000,24120,0,16);
            Deny("stationary member","LANE_OVERLAP",()=>EachNow());
            ui.Select(start);Deny("outside selection","LANE_OVERLAP",()=>EachNow());
            ui.Select(start+1);Deny("aligned","NO_CHANGE",()=>EachNow());
            ui.Add(new(Variant.Damage,guard.Tick+1,guard.X,1));ui.Select(start+2);
            Deny("protected destination","LANE_OVERLAP",()=>EachNow());
            ui.Add(new(Variant.ExUp,25001,6,3));ui.Select(start+3);
            var p=EachNow();ui.Cancel();Deny("cancelled","STALE",()=>ui.ConfirmPattern(p));
            p=EachNow();ui.PlanPattern(doc.View.Key,new(1,0,3,4));Deny("other mode","STALE",()=>ui.ConfirmPattern(p));
            p=EachNow();ui.Context(EditMode.Unfocused);Deny("lost","STALE",()=>ui.ConfirmPattern(p));
            Deny("focus","FOCUS",()=>EachNow());ui.Context(EditMode.Canvas);
            p=EachNow();doc.InjectPublication(true);
            try{Deny("rollback","INJECTED_VIEW",()=>ui.ConfirmPattern(p));}finally{doc.InjectPublication(false);}
            p=EachNow();new Controller(doc).Add(new(Variant.ExUp,30000,0,1));
            Deny("other editor","STALE",()=>ui.ConfirmPattern(p));
            ui.Paste(36000,0);Need(doc.View.Items[^1].Reference!.Short==new Shape(Variant.ExUp,36000,0,2),"clipboard");
            ui.Add(new(Variant.ExUp,24119,0,1));ui.Add(new(Variant.ExUp,1_000_000_000,0,1));
            ui.Select(doc.View.Items.Length-2,doc.View.Items.Length-1);
            Deny("upper limit","BOUNDS",()=>ui.PlanPattern(doc.View.Key,Spec(Group)));
            var bulk=new Document(DeskSeeds.Open(key));var control=new Controller(bulk);
            bulk.Apply(bulk.View.Key,Enumerable.Range(0,512).Select(i=>Op.Add(new Shape(
                Variant.Damage,48001L+i/16*120L,i%16,1))).ToArray());
            control.Box(48000,52000,0,16);var prior=bulk.View;
            var batch=control.PlanPattern(prior.Key,Spec(Each));
            Need(batch.Rows.Length==512,"large");control.ConfirmPattern(batch);control.Undo();
            Need(bulk.View.Key.Hash==prior.Key.Hash,"large undo");control.Redo();
            control.Box(48000,52000,0,16);
            Need(control.Selection.Length==512,"large redo");
            var mini=new Document(DeskSeeds.Open(key));var u=new Controller(mini);
            u.Add(new(Variant.ExUp,99999,0,1));u.Select(start);
            var digit=u.PlanPattern(mini.View.Key,Spec(Each,100,2));
            var estimated=mini.View.Ledger.CheckGroup(mini.View,digit.Rows);
            u.ConfirmPattern(digit);
            Need(mini.View.Items[^1].Tick==100080&&mini.View.Ledger.Receipt==estimated.Receipt,"six digits");
            foreach(var div in new[]{1,2,3,4,5,6,7,8,12,16,24,32,48})foreach(var percent in new[]{25,50,75,100}){
                u.Add(new(Variant.ExUp,19247,4,1));u.Select(start+1);
                long dt=mini.Snap(19247,div)-19247;
                long target=19247+(long)decimal.Round(dt*percent/100m,0,MidpointRounding.AwayFromZero);
                if(target!=19247){
                    var ticket=u.PlanPattern(mini.View.Key,Spec(Each,percent,div));
                    Need(ticket.Rows.Single().After!.Tick==target,"partial");
                    u.ConfirmPattern(ticket);u.Undo();groups++;
                }
                u.Undo();snaps++;
            }
        }
        LabFiles.Write(Path.Combine(DeskProgram.Results,"align-edges.json"),new{
            verdict="PASS",production="LOCKED",formalCells=0,merge=false,phaseB=false,snaps,groups,refused});
    }
}
