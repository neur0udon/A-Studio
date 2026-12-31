namespace AStudio;

// Use the same view / session transition as the real toolbar. The Avalonia
// surface only invalidates after this method has accepted the request.
internal static class InspectTrials {
    static void Need(bool ok,string id){if(!ok)throw new InvalidDataException("inspect "+id);}
    internal static void Run(){
        var root=DeskProgram.Child(DeskProgram.Data,"look",true);
        var storePath=DeskProgram.Child(root,"store",true);
        var pairs=DeskProgram.Child(root,"pairs",true);
        var logs=new List<object>();
        int transitions=0,stale=0,busy=0,commits=0;
        var tracks=new[]{"B","T","G"}.Concat(DeskSeeds.Names).ToArray();
        var saved=new Dictionary<string,RevisionKey>();
        using(var store=new DeskStore(storePath)){
            var s=new DeskSession(store,new DeskPrefs(DeskProgram.Child(root,"prefs",true)));
            foreach(var k in tracks){
                if(k!="B")s.Switch(k);
                var d=s.Doc;var r=s.Router;var c=r.Control;
                Need(s.Cursor==null&&!s.CursorPinned,"switch");
                c.Add(new(Variant.ExUp,30123,2,4));c.Add(new(Variant.FlickAuto,30123,6,1));
                var initial=d.View.Key;
                foreach(var mode in Enum.GetValues<TimingMode>()){
                    var prior=d.View;
                    int canceled=0;
                    bool Clear(){c.DiscardPattern();canceled++;return true;}
                    s.JumpTo(30123,2,Clear);
                    Need(s.CursorPinned&&s.SelectAtLocation(prior.Key,30123)==2,"selection");
                    RepeatDraft plan;
                    if(mode==TimingMode.Transfer){
                        s.FreezeSelection(prior.Key);s.JumpTo(50077,8,Clear);
                        plan=s.PreviewClip(prior.Key,s.Pin!.Value,false);
                    }else plan=c.PlanPattern(prior.Key,mode==TimingMode.Copies?
                        new(32,2,0,4):new(1,0,0,4,mode));
                    var pin=s.Pin;var selected=c.Selection;var io=d.Meter;
                    foreach(bool end in new[]{true,false,true}){
                        s.InspectDraft(plan,end);transitions++;
                        long t=end?plan.Last:plan.First;
                        Need(s.Origin<=t&&t<=s.Origin+s.Range&&s.Location==pin!.Value.Tick&&s.Cursor==pin&&s.Pin==pin&&
                            s.CursorPinned&&ReferenceEquals(c.Pattern,plan)&&ReferenceEquals(prior,d.View)&&
                            selected==c.Selection&&d.Meter==io&&canceled==0,"view only");
                    }
                    if(mode==TimingMode.Transfer)s.ApplyClip(plan);else c.ConfirmPattern(plan);
                    var changed=d.View.Key;
                    Need(changed.Revision==prior.Key.Revision+1&&changed.Hash!=initial.Hash&&
                        !s.CursorPinned&&s.Cursor==null&&s.Pin==null&&s.Location==null&&c.Pattern==null,"commit");
                    double old=s.Origin;
                    try{s.InspectDraft(plan,true);throw new InvalidDataException("stale");}
                    catch(ChartEditException ex)when(ex.Code=="STALE"){stale++;}
                    Need(old==s.Origin,"stale moved viewport");
                    c.Undo();Need(d.View.Key.Hash==initial.Hash,"undo");
                    c.Redo();Need(d.View.Key.Hash==changed.Hash,"redo");
                    c.Undo();Need(d.View.Key.Hash==initial.Hash,"back");
                    commits++;
                }
                s.JumpTo(30123,2,null);s.SelectAtLocation(d.View.Key,30123);
                int calls=0;
                bool Dismiss(){calls++;c.DiscardPattern();return true;}
                void RejectJump(){
                    var key=d.View.Key;var point=s.Cursor;var origin=s.Origin;var preview=c.Preview;
                    try{s.JumpTo(80000,null,Dismiss);throw new InvalidDataException("expected busy");}
                    catch(ChartEditException ex)when(ex.Code=="CAPTURE"){busy++;}
                    Need(s.Origin==origin&&s.Cursor==point&&s.Location==30123&&s.CursorPinned&&
                        calls==0&&preview==c.Preview&&r.Captured&&key==d.View.Key,"no side effects");
                }
                Need(r.Button(d.View.Key,"tools.select"),"tool");
                var token=r.Begin(d.View.Key,new(30123,2));Need(token!=0,"pointer");
                RejectJump();r.LoseCapture(token);
                s.SelectAtLocation(d.View.Key,30123);
                Need(r.KeyDown(d.View.Key,new Chord("Right",Ctrl:true),out long held),"nudge");
                RejectJump();
                Need(r.KeyUp("Right",held)&&d.View.Key.Revision==19&&!s.CursorPinned,"release");
                c.Undo();Need(d.View.Key.Hash==initial.Hash,"nudge undo");
                c.Redo();Need(d.View.Key.Revision==21,"nudge redo");
                s.JumpTo(60000,0,null);
                s.PreviewClip(d.View.Key,s.Pin!.Value,false);
                s.JumpTo(30123,null,Dismiss);
                Need(calls==1&&!s.CursorPinned&&c.Pattern==null&&s.Pin==null&&s.Location==30123,"explicit jump");
                store.Save(k);
                var frame=d.View;
                Need(!frame.Dirty&&frame.UndoCount==3&&frame.RedoCount==0,"history");
                saved[k]=frame.Key;
            }
        }
        using(var store=new DeskStore(storePath)){
            foreach(var k in tracks){
                var d=store.Open(k);var frame=d.View;
                Need(frame.Key.Hash==saved[k].Hash&&frame.Key.Revision==21&&!frame.Dirty&&
                     frame.Key.Document!=saved[k].Document,"reopen");
                var notes=frame.Items.Where(n=>n.Tick==30123).OrderBy(n=>n.X).ToArray();
                Need(notes.Length==2&&notes[0].X==3&&notes[1].X==7,"final position");
                var chart=DeskExports.Save(d,pairs);
                logs.Add(new{track=k,frame.Key.Hash,frame.Key.Document,frame.Key.Revision,chart=Path.GetFileName(chart)});
            }
        }
        // Two directions of the same short-key class still count as one category.
        var mono=new Document(DeskSeeds.Open("B"));
        var group=new Controller(mono);
        group.Add(new(Variant.FlickAuto,31000,0,1));group.Select(39);group.Turn(Variant.FlickLeft);
        group.Add(new(Variant.FlickAuto,31000,1,1));group.Select(40);group.Turn(Variant.FlickRight);
        var one=new Locator(mono.View);
        Need(one.Find(mono.View.Key,LocateKind.Chord,Traverse.Last,0).Tick==31000,"same kind chord");
        try{one.Find(mono.View.Key,LocateKind.Mixed,Traverse.Last,0);throw new InvalidDataException("mono");}
        catch(ChartEditException ex)when(ex.Code=="MISS"){}
        group.Add(new(Variant.Damage,31000,2,1));
        var two=new Locator(mono.View);
        Need(two.Find(mono.View.Key,LocateKind.Mixed,Traverse.Last,0).Tick==31000,"mixed");
        LabFiles.Write(Path.Combine(DeskProgram.Results,"look.json"),new{verdict="PASS",production="LOCKED",formalCells=0,
           merge=false,phaseB=false,gui=false,audio=false,transitions,stale,busy,commits,sameClass=true,logs});
    }
}
