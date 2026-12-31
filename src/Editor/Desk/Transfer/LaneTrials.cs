namespace AStudio;

internal static class LaneTrials {
    static void Need(bool ok,string name){if(!ok)throw new InvalidDataException("lane search "+name);}
    static void Refuse(string code,Action a){
        try{a();}catch(ChartEditException e)when(e.Code==code){return;}
        throw new InvalidDataException("expected "+code);
    }
    internal static void Run(){
        var file=Path.Combine(DeskProgram.Data,"store");
        var lab=Path.Combine(DeskProgram.Data,"transfer");
        if(!File.Exists(Path.Combine(lab,"phase-4.json"))||!File.Exists(Path.Combine(file,"desk.lock")))
            throw new InvalidOperationException("Requires isolated transfer trials");
        var cases=new List<object>();int attempts=0,kept=0,found=0,denied=0;
        using(var store=new DeskStore(file)){
            var s=new DeskSession(store,new DeskPrefs(Path.Combine(lab,"prefs")));
            s.Switch("T");
            var first=s.Doc;var source=first.View.Key;
            Need(source.Revision==14&&s.SelectAtLocation(source,24120)==4,"source");
            var clip=s.FreezeSelection(source);
            foreach(string k in new[]{"B","G"}.Concat(DeskSeeds.Names)){
                s.Switch(k);var d=s.Doc;var f=d.View;var c=s.Router.Control;var io=d.Meter;
                Need(f.Key.Revision==(k=="B"?7:14),"initial");
                var times=new SortedSet<long>{0,14400,19209,24000,24120,24240,24360,26000,26001,DeskMotion.Limit};
                foreach(var n in f.Items)times.Add(n.Tick);
                var lines=new List<object>();
                foreach(long tick in times){
                    string result="";
                    for(int x=0;x<16;x++){
                        attempts++;var p=new ChartPoint(tick,x);
                        s.JumpTo(tick,x,null);
                        try{
                            var draft=s.NearestClip(f.Key,p,false);
                            var at=draft.Placement!.Anchor;
                            Need(at.Tick==tick&&ReferenceEquals(c.Pattern,draft)&&draft.Rows.Length==4&&s.Pin==p,"proposal");
                            if(at.Lane==x)kept++;else found++;
                            result+=at.Lane.ToString("X1");
                            for(int i=0;i<4;i++){
                                var n=clip.Notes[i];
                                Need(draft.Rows[i].After==n with{Tick=tick,X=n.X-clip.Left+at.Lane},"shape");
                            }
                        }catch(ChartEditException e)when(e.Code=="NO_SPACE"){
                            Need(c.Pattern==null,"empty proposal");denied++;result+="-";
                        }
                        Need(ReferenceEquals(d.View,f)&&s.Pin==p&&s.CursorPinned&&s.Clip==clip,"no edit");
                    }
                    lines.Add(new{tick,result});
                }
                c.DiscardPattern();
                Need(d.Meter==io&&!f.Dirty,"I/O");
                cases.Add(new{track=k,hash=f.Key.Hash,lines});
            }
            Need(first.View.Key==source&&!store.HasUnsaved,"source unchanged");
        }
        var root=DeskProgram.Child(DeskProgram.Data,"lane-edge",true);
        string folder=DeskProgram.Child(root,"store",true);
        var expected=new Dictionary<string,string>();
        using(var store=new DeskStore(folder)){
            var s=new DeskSession(store,new DeskPrefs(DeskProgram.Child(root,"prefs",true)));
            var c=s.Router.Control;
            // The second key at +120 is the only obstacle. Both neighbours fit.
            c.Add(new(Variant.ExUp,31000,0,1));c.Add(new(Variant.Damage,31120,1,1));
            c.Select(39,40);s.FreezeSelection(s.Doc.View.Key);
            const long last=DeskMotion.Limit-120;
            Need(DeskSession.CanRelocate(s.Clip,new(last,15),"BOUNDS")&&
                DeskSession.CanRelocate(s.Clip,new(last,0),"LANE_OVERLAP")&&
                !DeskSession.CanRelocate(s.Clip,new(last+1,15),"BOUNDS")&&
                !DeskSession.CanRelocate(s.Clip,new(last+1,0),"BOUNDS")&&
                !DeskSession.CanRelocate(s.Clip,new(last,15),"DIRECTION_SOURCE")&&
                !DeskSession.CanRelocate(null,new(last,15),"BOUNDS"),"time limit hint");
            foreach(string k in new[]{"T","G"}.Concat(DeskSeeds.Names)){
                s.Switch(k);
                var d=s.Doc;var ui=s.Router.Control;
                ui.Add(new(Variant.Damage,40120,6,1));
                ui.Add(new(Variant.ExUp,41000,0,16));
                var key=d.View.Key;var point=new ChartPoint(40000,5);
                s.JumpTo(40000,5,null);
                Refuse("LANE_OVERLAP",()=>s.PreviewClip(key,point,false));
                var plan=s.NearestClip(key,point,false);
                Need(plan.Placement!.Anchor==new ChartPoint(40000,4)&&s.Pin==point&&
                    plan.Rows[1].After!.Tick==40120&&plan.Rows[1].After!.X==5,"tie");
                s.InspectDraft(plan,true);s.InspectDraft(plan,false);
                Refuse("NO_SPACE",()=>s.NearestClip(key,new(41000,0),false));
                Refuse("STALE",()=>s.ApplyClip(plan));
                Refuse("BOUNDS",()=>s.NearestClip(key,new(DeskMotion.Limit,1),false));
                Need(d.View.Key==key&&ui.Pattern==null,"rejected");
                plan=s.NearestClip(key,point,false);
                s.ApplyClip(plan);var end=d.View.Key;
                Need(end.Revision==3&&s.Pin==null&&s.Cursor==null,"apply");
                ui.Undo();Need(d.View.Key.Hash==key.Hash,"undo");ui.Redo();Need(d.View.Key.Hash==end.Hash,"redo");
                store.Save(k);expected[k]=end.Hash;
            }
            s.Switch("B");c=s.Router.Control;
            c.Add(new(Variant.FlickAuto,33000,0,1));c.Select(41);c.Turn(Variant.FlickLeft);
            c.Select(41);s.FreezeSelection(s.Doc.View.Key);
            s.Switch("G");
            Refuse("DIRECTION_SOURCE",()=>s.NearestClip(s.Doc.View.Key,new(70000,0),false));
            var fallback=s.NearestClip(s.Doc.View.Key,new(70000,0),true);
            Need(fallback.Rows.Single().After!.Kind==Variant.FlickAuto,"explicit basic");
            s.Router.Control.DiscardPattern();
            store.Save("B");
        }
        string outDir=DeskProgram.Child(root,"read",true);
        using(var store=new DeskStore(folder)){
            foreach(var (k,h) in expected){
                var d=store.Open(k);
                Need(!d.View.Dirty&&d.View.Key.Hash==h&&d.View.Key.Revision==5,"readback");
                DeskExports.Save(d,outDir);
            }
        }
        LabFiles.Write(Path.Combine(DeskProgram.Results,"lanes.json"),new{verdict="PASS",production="LOCKED",formalCells=0,
            merge=false,phaseB=false,audio=false,gui=false,cases,expected,attempts,kept,found,denied,hintChecks=6});
    }
}
