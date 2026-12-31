namespace AStudio;

internal static partial class TransferTrials {
    internal static void Edges(){
        var root=DeskProgram.Child(DeskProgram.Data,"transfer-boundary",true);
        var folder=DeskProgram.Child(root,"store",true);
        var prefs=new DeskPrefs(DeskProgram.Child(root,"prefs",true));
        var denied=new List<object>();var replayed=new List<object>();
        string savedTarget="",savedThird="",discarded="";
        void Reject(Document d,string id,string reason,Action act){
            var old=d.View;var count=d.History().Length;var before=d.Snapshot(old.Key);
            try{act();}catch(ChartEditException ex)when(ex.Code==reason){
                Need(ReferenceEquals(d.View,old)&&count==d.History().Length&&before.AsSpan().SequenceEqual(d.Snapshot(old.Key)),id);
                denied.Add(new{id,reason});return;
            }
            throw new InvalidDataException("Expected "+id+" "+reason);
        }
        using(var store=new DeskStore(folder)){
            var s=new DeskSession(store,prefs);var d1=s.Doc;var a=s.Router.Control;
            int m=d1.View.Items.Length;
            a.Add(new(Variant.FlickAuto,101,5,2));a.Select(m);a.Turn(Variant.FlickLeft);
            a.Add(new(Variant.ExUp,101,7,2));a.Add(new(Variant.FlickAuto,112,1,1));
            a.Select(m+2);a.Turn(Variant.FlickRight);
            a.Select(m+2,m,m+1);a.Copy();
            var snap=s.FreezeSelection(d1.View.Key);
            Need(snap.Home==new ChartPoint(101,1),"box base");
            int oldN=d1.View.Items.First(i=>i.Reference?.Short.Kind==Variant.Flick).Index;
            int readOnly=d1.View.Items.First(i=>i.Reference==null).Index;
            a.Select(m,oldN);
            Reject(d1,"mix N","N_CREATE",()=>s.FreezeSelection(d1.View.Key));
            a.Select(m,readOnly);
            Reject(d1,"mix protected","PROTECTED",()=>s.FreezeSelection(d1.View.Key));
            Need(ReferenceEquals(snap,s.Clip),"retain last valid");
            a.Select(m,m+1,m+2);a.Delete();
            Need(s.Clip!.Notes.Length==3,"deleted source snapshot");a.Undo();
            Need(a.Selection.IsEmpty&&s.Clip==snap,"source undo");
            s.Switch("T");
            var d2=s.Doc;var b=s.Router.Control;int start=d2.View.Items.Length;
            b.Add(new(Variant.ExUp,500,0,1));
            b.Add(new(Variant.FlickAuto,27000,1,2));b.Select(start+1);b.Turn(Variant.FlickLeft);
            b.Add(new(Variant.FlickAuto,27000,3,2));b.Select(start+2);b.Turn(Variant.FlickRight);
            RepeatDraft Plan(long t,int x,bool basic=false)=>s.PreviewClip(s.Doc.View.Key,new(t,x),basic);
            Reject(d2,"wrong width","DIRECTION_SOURCE",()=>Plan(500,1));
            var basic=Plan(500,1,true);
            Need(basic.Rows.Select(i=>i.After!.Kind).SequenceEqual(new[]{Variant.FlickAuto,Variant.ExUp,Variant.FlickAuto}),"explicit default");
            b.Add(new(Variant.FlickAuto,27000,5,1));b.Select(start+3);b.Turn(Variant.FlickRight);
            var valid=Plan(500,1);
            Need(valid.Rows.Select(i=>i.After!).SequenceEqual(new[]{new Shape(Variant.FlickLeft,500,5,2),
                new Shape(Variant.ExUp,500,7,2),new Shape(Variant.FlickRight,511,1,1)}),"exact coordinates");
            Reject(d2,"last tick plus one","BOUNDS",()=>Plan(999999990,8));
            Reject(d2,"prior valid","STALE",()=>s.ApplyClip(valid));
            var limit=Plan(999999989,8);
            Need(limit.Last==1_000_000_000&&limit.Rows.Max(n=>n.After!.X+n.After!.Width)==16,"last legal");
            Reject(d2,"right","BOUNDS",()=>Plan(500,9));
            Reject(d2,"negative lane","BOUNDS",()=>Plan(500,-1));
            Reject(d2,"negative tick","BOUNDS",()=>Plan(-1,0));
            Reject(d2,"occupied R","LANE_OVERLAP",()=>Plan(489,0));
            valid=Plan(500,1);s.PinPlacement(new(620,1));
            Reject(d2,"moved anchor","STALE",()=>s.ApplyClip(valid));
            valid=Plan(500,1);s.Router.Context(EditMode.Unfocused);
            Reject(d2,"blur","STALE",()=>s.ApplyClip(valid));
            Reject(d2,"lost focus","FOCUS",()=>Plan(620,1));
            s.Router.Context(EditMode.Canvas);
            valid=Plan(500,1);var old=s.Router;s.Switch("G");
            var d3=s.Doc;var c=s.Router.Control;
            Reject(d3,"foreign draft","STALE",()=>s.ApplyClip(valid));
            Reject(d2,"retired control","FOCUS",()=>old.Control.Undo());
            s.Switch("T");b=s.Router.Control;
            Reject(d2,"round trip","STALE",()=>s.ApplyClip(valid));
            var router=s.Router;
            Need(router.Button(d2.View.Key,"tools.select"),"select");
            var press=router.Begin(d2.View.Key,new(500,0));
            Need(press>0&&router.Update(press,new(500,2))&&router.Captured,"armed");
            var state=d2.View;
            s.Switch("G");c=s.Router.Control;
            Need(!router.End(press,new(500,2))&&ReferenceEquals(state,d2.View)&&!router.Captured,"late input");
            Need(!s.Router.End(press,new(500,2))&&c.Selection.IsEmpty,"foreign token");
            valid=Plan(500,1,true);s.ForgetClip();
            Reject(d3,"erased","STALE",()=>s.ApplyClip(valid));
            s.Switch("B");a=s.Router.Control;
            a.Select(m,m+1,m+2);
            var copy=s.FreezeSelection(d1.View.Key);
            valid=Plan(30000,1);
            Need(!ReferenceEquals(copy,s.FreezeSelection(d1.View.Key)),"new snapshot");
            Reject(d1,"same values replaced","STALE",()=>s.ApplyClip(valid));
            s.Switch("T");b=s.Router.Control;
            var stamp=Plan(500,1);b.Undo();b.Redo();
            Reject(d2,"same bytes different revision","STALE",()=>s.ApplyClip(stamp));
            var kept=d2.View;var plan=Plan(500,1);
            d2.InjectPublication(true);
            try{Reject(d2,"injected","INJECTED_VIEW",()=>s.ApplyClip(plan));}finally{d2.InjectPublication(false);}
            Need(ReferenceEquals(kept,d2.View),"rollback");
            store.SaveAll();
            var p2=d2.View.Key;var p3=d3.View.Key;
            s.ApplyClip(Plan(500,1));s.ApplyClip(Plan(620,1));
            s.Switch("B");s.ApplyClip(Plan(30000,1));
            s.Switch("T");b=s.Router.Control;
            b.Undo();b.Undo();
            Need(!d2.View.Dirty&&d2.View.Key.Hash==p2.Hash&&d2.View.Key.Revision==p2.Revision+4&&
                d1.View.Dirty&&d3.View.Key==p3&&store.HasUnsaved,"saved vs modified history");
            store.Save("B");
            Need(!d1.View.Dirty&&!d2.View.Dirty&&!d3.View.Dirty&&store.HasUnsaved,"history still pending");
            store.Save("T");
            Need(!store.HasUnsaved&&d2.View.RedoCount==2,"history persisted");
            s.Switch("B");s.ApplyClip(Plan(31000,1));
            s.Switch("T");b=s.Router.Control;
            b.Redo();Need(d2.View.RedoCount==1,"partial redo");
            s.ApplyClip(Plan(850,2,true));
            Need(d2.View.RedoCount==0&&d2.View.Items[^3].Reference!.Short.Kind==Variant.FlickAuto,"branch");
            store.Save("T");savedTarget=d2.View.Key.Hash;
            Need(store.HasUnsaved&&d1.View.Dirty,"unrelated dirty");
            store.SaveAll();Need(!store.HasUnsaved,"flush");
            s.Switch("G");c=s.Router.Control;
            savedThird=d3.View.Key.Hash;
            var preview=Plan(1000,2,true);
            Need(!store.HasUnsaved&&ReferenceEquals(c.Pattern,preview),"preview is not an edit");
            c.Cancel();s.ApplyClip(Plan(1000,2,true));discarded=d3.View.Key.Hash;
            Need(store.HasUnsaved&&discarded!=savedThird,"unsaved");
            foreach(var pair in new[]{("B",d1),("T",d2),("G",d3)}){
                var expected=pair.Item2;
                for(int i=0;i<2;i++){
                    var replica=new Document(DeskSeeds.Open(pair.Item1));
                    foreach(var entry in expected.History())replica.Replay(entry);
                    var v=replica.View;var f=expected.View;
                    Need(v.Key.Hash==f.Key.Hash&&v.Key.Revision==f.Key.Revision&&v.RedoCount==f.RedoCount&&
                        v.UndoCount==f.UndoCount&&replica.Snapshot(v.Key).AsSpan().SequenceEqual(expected.Snapshot(f.Key)),"replay");
                    replayed.Add(new{key=pair.Item1,run=i,r=v.Key.Revision,v.Key.Hash,v.UndoCount,v.RedoCount});
                }
            }
        }
        using(var store=new DeskStore(folder)){
            var s=new DeskSession(store,prefs);
            s.Switch("T");Need(s.Doc.View.Key.Hash==savedTarget&&!s.HasUnsaved&&s.Clip==null,"saved");
            s.Switch("G");Need(s.Doc.View.Key.Hash==savedThird&&s.Clip==null&&s.Pin==null&&s.Router.Control.Pattern==null,"discarded");
            var d=s.Doc;var c=s.Router.Control;int i=d.View.Items.Length;
            c.Add(new(Variant.ExUp,42000,0,1));c.Select(i);c.Turn(Variant.ExRotateLeft);c.Select(i);
            var exact=s.FreezeSelection(d.View.Key);
            s.Switch("T11-E");d=s.Doc;c=s.Router.Control;
            int index=d.View.Items.First(q=>q.Tick==14400&&q.Reference==null).Index;
            Reject(d,"Ex direction","DIRECTION_SOURCE",()=>s.PreviewClip(d.View.Key,new(56000,1),false));
            Reject(d,"protected tail","LANE_OVERLAP",()=>s.PreviewClip(d.View.Key,new(14400,2),true));
            var n=d.View.Items.First(t=>t.Reference?.Short.Kind==Variant.Flick);
            Reject(d,"occupied N","LANE_OVERLAP",()=>s.PreviewClip(d.View.Key,new(n.Tick,n.X),true));
            var ok=s.PreviewClip(d.View.Key,new(56000,1),true);
            Need(ok.Rows.Single().After!.Kind==Variant.ExUp,"explicit U");s.ApplyClip(ok);
            c.Select(d.View.Items.Length-1,index);
            Reject(d,"mixed tail","PROTECTED",()=>s.FreezeSelection(d.View.Key));
            Need(ReferenceEquals(exact,s.Clip),"tail rejected");
            c.Select(d.View.Items.Length-1);c.Copy();s.FreezeSelection(d.View.Key);s.ForgetClip();
            c.Paste(56500,2);Need(d.View.Items[^1].Tick==56500,"local clipboard");
        }
        var large=new Document(DeskSeeds.Open("B"));var u=new Controller(large);
        large.Apply(large.View.Key,Enumerable.Range(0,513).Select(i=>Op.Add(new Shape(Variant.Damage,48000+i/16*120,i%16,1))).ToArray());
        u.Box(48000,53000,0,16);
        Reject(large,"513","GROUP_SIZE",()=>u.Freeze(large.View.Key,"B"));
        u.Box(48000,51840,0,16);
        var bulk=u.Freeze(large.View.Key,"B");
        Need(bulk.Notes.Length==512,"cap");
        u.ConfirmPattern(u.PlanPlacement(large.View.Key,new(bulk,new(60000,0),false),0));
        u.Undo();u.Redo();
        Need(large.View.Items.Length==39+513+512,"512 committed");
        LabFiles.Write(Path.Combine(DeskProgram.Results,"transfer-edges.json"),new{
            verdict="PASS",production="LOCKED",formalCells=0,phaseB=false,merge=false,denied,replayed,
            savedTarget,savedThird,discarded,clipRows=512,gui=false,audio=false});
    }
}
