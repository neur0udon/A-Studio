using System.Diagnostics;
namespace AStudio;

internal static partial class TransferTrials {
    static void Need(bool ok,string test){if(!ok)throw new InvalidDataException("transfer: "+test);}
    static void Seed(Controller c,Document d){
        int m=d.View.Items.Length;
        c.Add(new(Variant.FlickAuto,19209,5,2));c.Select(m);c.Turn(Variant.FlickLeft);
        c.Add(new(Variant.ExUp,19209,7,2));
        c.Add(new(Variant.FlickAuto,19220,1,1));c.Select(m+2);c.Turn(Variant.FlickRight);
        c.Add(new(Variant.Damage,19329,3,2));
        c.Select(m+3,m+1,m+2,m);
        c.ConfirmPattern(c.PlanPattern(d.View.Key,new(1,2,0,4)));
    }
    static void MoveSecond(DeskSession s,int m){
        var d=s.Doc;var r=s.Router;var c=r.Control;var key=d.View.Key;
        var pane=new Viewport(d,1080,680,1,23640,1440);
        CanvasPixel At(int x)=>new(pane.X(x+.5),pane.Y(24120));
        Need(r.Button(key,"tools.select"),"tool");
        c.Select(Enumerable.Range(m+8,8).ToArray());
        long token=r.BeginPixel(key,pane,At(4));
        Need(token>0&&r.Captured,"capture");
        Need(r.UpdatePixel(token,pane,At(6))&&r.DragBlockReason!=null&&c.Preview.IsEmpty,"cross occupied");
        Need(r.UpdatePixel(token,pane,At(11))&&r.DragBlockReason==null&&c.Preview.Length==8&&d.View.Key==key,"valid end");
        Need(r.EndPixel(token,pane,At(11))&&!r.Captured&&c.Selection.IsEmpty&&d.View.Key.Revision==5,"one drag");
        Need(!r.EndPixel(token,pane,At(10))&&d.View.Key.Revision==5,"duplicate release");
    }
    internal static void Run(string root,int phase){
        string Log(int n)=>Path.Combine(root,$"phase-{n}.json");
        Need(!File.Exists(Log(phase))&&(phase==1||File.Exists(Log(phase-1))),"phase order");
        var prev=phase==1?null:LabFiles.Digest(File.ReadAllBytes(Log(phase-1)));
        string pairs=DeskProgram.Child(root,"pairs",phase==1);
        using var store=new DeskStore(DeskProgram.Child(DeskProgram.Data,"store",phase==1));
        var s=new DeskSession(store,new DeskPrefs(DeskProgram.Child(root,"prefs",phase==1)));
        var traces=new List<object>();var checks=new List<object>();
        void Record(string stage,int revision){
            var key=s.Track;var d=s.Doc;
            store.Save(key);var v=d.View;
            Need(!v.Dirty&&v.Key.Revision==revision&&v.Key.Hash==LabFiles.Digest(d.Snapshot(v.Key)),key+stage);
            var chart=DeskExports.Save(d,DeskProgram.Child(pairs,stage));
            var side=Path.ChangeExtension(chart,".journal.json");
            Need(new FileInfo(side).Length==v.Ledger.Receipt&&File.ReadAllBytes(chart).AsSpan().SequenceEqual(d.Snapshot(v.Key)),"sizes");
            traces.Add(new{key,name=stage,r=revision,v.Key.Hash,v.Key.Document,v.UndoCount,v.RedoCount,bytes=v.Ledger.Receipt,chart=Path.GetFileName(chart)});
        }
        Need(s.Clip==null&&s.Pin==null&&!s.Router.Captured&&s.Track=="B","new session");
        if(phase==1)Seed(s.Router.Control,s.Doc);
        Record("donor"+phase,7);
        var donor=s.Doc;var hash=donor.View.Key;
        if(phase==1){
            s.Router.Control.Select(Enumerable.Range(39,8).Reverse().ToArray());
            var snapshot=s.FreezeSelection(hash);
            Need(snapshot.First==19209&&snapshot.Left==1&&snapshot.Notes.Length==8,"independent anchor");
        }
        foreach(var name in new[]{"T","G"}.Concat(DeskSeeds.Names)){
            var old=s.Router;var oldDoc=s.Doc;s.Switch(name);
            Need(!old.Status(oldDoc.View.Key,"tools.select").Enabled&&s.Pin==null&&s.Cursor==null,"retire");
            var d=s.Doc;var c=s.Router.Control;
            int m=name.Length==1?39:40;
            void Stamp(long tick,bool basic){
                var before=d.View;s.PinPlacement(new(tick,0));
                var plan=s.PreviewClip(before.Key,s.Pin!.Value,basic);
                Need(ReferenceEquals(before,d.View)&&plan.Rows.Length==8&&plan.First==tick,"preview");
                var cost=before.Ledger.CheckGroup(before,plan.Rows);
                s.ApplyClip(plan);var after=d.View;
                Need(after.Key.Revision==before.Key.Revision+1&&after.UndoCount==before.UndoCount+1&&
                    d.History()[^1].Changes.SequenceEqual(plan.Rows)&&c.Pattern==null&&c.Selection.IsEmpty&&
                    cost.Receipt==after.Ledger.Receipt&&cost.Compact==after.Ledger.Compact&&s.Pin==null,"stamp");
            }
            switch(phase){
                case 1:
                    Stamp(24000,true);Record("foundation",1);
                    c.Select(m,m+4);c.Turn(Variant.FlickLeft);
                    c.Select(m+2,m+6);c.Turn(Variant.FlickRight);Record("directions",3);
                    Stamp(24120,false);Record("interleave",4);
                    MoveSecond(s,m);Record("moved",5);
                    c.Select(Enumerable.Range(m+8,8).Reverse().ToArray());
                    var plan=c.PlanPattern(d.View.Key,new(1,0,0,4,TimingMode.ByTick));
                    Need(plan.Rows.Length==2&&plan.Rows.All(t=>t.After!.Tick==t.Before!.Tick-11),"snapped");
                    c.ConfirmPattern(plan);Record("snapped",6);
                    c.Undo();Record("undo",7);break;
                case 2:
                    Need(d.View.RedoCount==1,"pending redo");
                    c.Redo();Record("redo",8);
                    c.Undo();c.Undo();c.Undo();
                    Need(d.View.RedoCount==3,"three redo");Record("back",11);break;
                case 3:
                    Need(d.View.RedoCount==3,"stored redo");
                    c.Redo();c.Redo();c.Redo();Record("restore",14);break;
                case 4:
                    Need(d.View.Items.Length==m+16&&d.View.RedoCount==0&&d.View.UndoCount==6,"final");
                    c.Box(24120,24121,0,16);Need(c.Selection.Length==4,"mixed chord");c.Clear();
                    Record("read",14);break;
            }
            Need(donor.View.Key==hash&&!store.HasUnsaved,"source or dirty");
            checks.Add(new{name,donor=hash.Hash,drag=phase==1});
        }
        s.Switch("B");Need(s.Doc.View.Key==hash&&s.Router.Control.Selection.IsEmpty,"source again");
        LabFiles.Write(Log(phase),new{verdict="PASS",production="LOCKED",formalCells=0,phaseB=false,merge=false,
            gui=false,audio=false,phase,pid=Environment.ProcessId,start=Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks,
            previous=prev,traces,checks});
    }
}
