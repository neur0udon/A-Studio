namespace AStudio;

// Exercises the same token, viewport, snap and transaction path as DeskCanvas.
// No Avalonia services or user workbench are needed. Only a new result is written.
internal static class DragTrials
{
    const long Beat=18600;
    const string Collision="LANE_OVERLAP";

    internal static void Run(){
        var cases=new List<object>();
        int assertions=0,blocks=0,commits=0;
        foreach(string layout in new[]{"B","T","G"}){
            string? reference=null;
            foreach(string name in new[]{
                "direct","cross","cross-release","return","bad-end","bad-direct-end","click",
                "escape","lost","blur","view","stale","selection","bounds","chart",
                "box","read-only","mixed","existing-N","forbidden-N","place","width","erase"
            }){
                var trial=new Trial(layout,name);
                trial.Run();
                if(name=="direct")reference=trial.TargetHash;
                if(name is "cross" or "cross-release" or "chart")
                    trial.Require(reference!=null&&trial.TargetHash==reference,"path-independent bytes");
                Collect(trial);
            }
        }
        foreach(var id in DeskSeeds.Names.Where(k=>k.StartsWith("T11-",StringComparison.Ordinal)||
                k.StartsWith("T10-",StringComparison.Ordinal)||k.StartsWith("G10-",StringComparison.Ordinal))){
            var trial=new Trial(id,"tail");
            trial.Run();
            Collect(trial);
        }
        void Collect(Trial trial){
            cases.Add(trial.Result);
            assertions+=trial.Assertions;
            blocks+=trial.Blocks;
            if(trial.TargetHash!=null)commits++;
        }
        LabFiles.Write(Path.Combine(LabFiles.RunRoot,"results","drag-trials.json"),new{
            verdict="PASS",production="LOCKED",formalCells=0,phaseB=false,merge=false,
            gui=false,audio=false,scope="InputRouter / Controller / Document",
            scenarios=cases.Count,assertions,blockedMotions=blocks,commits,
            noDragCommit=cases.Count-commits,undoRedoPairs=commits,cases
        });
    }

    sealed class Trial
    {
        readonly string layout,name;
        readonly Document doc;
        readonly InputRouter r;
        readonly Viewport pane;
        readonly int first;
        Controller Edit=>r.Control;
        RevisionKey Key=>doc.View.Key;
        Frame start=null!;
        (int Builds,int Reads) meter;
        long token,tick=Beat;
        double offset;
        string? firstReason,refusal,undoHash,redoHash;
        internal int Assertions {get;private set;}
        internal int Blocks {get;private set;}
        internal string? TargetHash {get;private set;}
        internal object Result=>new{
            layout,name,tick,grabOffset=offset,assertions=Assertions,blocks=Blocks,firstReason,refusal,
            original=doc.SourceHash,before=start.Key.Hash,after=Key.Hash,target=TargetHash,
            undoHash,redoHash,startRevision=start.Key.Revision,finalRevision=Key.Revision,
            builds=doc.Meter.Builds-meter.Builds,reads=doc.Meter.Reads-meter.Reads
        };

        internal Trial(string layout,string name){
            this.layout=layout;this.name=name;
            doc=new Document(DeskSeeds.Open(layout));
            first=doc.View.Items.Length;
            r=new InputRouter(doc);
            r.Configure(Variant.FlickAuto,1,4);
            if(name is "read-only" or "mixed")tick=doc.View.Items[0].Tick;
            if(name is "existing-N" or "forbidden-N")tick=doc.View.Items[2].Tick;
            if(name=="tail")tick=14400;
            pane=new Viewport(doc,960,600,1,Math.Max(0,tick-960),3840);
        }
        internal void Require(bool ok,string check){
            if(!ok)throw new InvalidDataException($"Drag · {layout} · {name} · {check}");
            Assertions++;
        }
        CanvasPixel At(int lane,long dt=0)=>new(pane.X(lane+.5),pane.Y(tick+dt)+offset);
        Shape Note(int index)=>doc.View.Items[index].Reference!.Short;
        void Add(int x,Variant kind=Variant.FlickAuto)=>Edit.Add(new(kind,tick,x,1));
        void Tool(string id)=>Require(r.Button(Key,id),"tool "+id);
        void Freeze(){start=doc.View;meter=doc.Meter;}
        void Start(int lane){
            Freeze();
            token=r.BeginPixel(Key,pane,At(lane));
            Require(token>0&&r.Captured&&r.DragBlockReason==null,"capture");
        }
        void Unchanged()=>Require(ReferenceEquals(start,doc.View)&&meter==doc.Meter&&
            doc.History().Length==start.Key.Revision,"unchanged frame, history and meter");
        void Idle()=>Require(!r.Captured&&r.DragBlockReason==null&&Edit.Preview.IsEmpty,"no armed preview");
        void Block(int lane,int conflict){
            Require(r.UpdatePixel(token,pane,At(lane)),"held over obstruction");
            Require(r.Captured&&Edit.Preview.IsEmpty&&r.DragBlockReason is {} why&&
                why.Contains($"tick {tick}")&&why.Contains($"X {conflict:D2}"),"specific collision, no preview");
            firstReason??=r.DragBlockReason;Blocks++;
            Unchanged();
        }
        void Reject(string code,Action action){
            try{action();}
            catch(ChartEditException e)when(e.Code==code){
                refusal=code;Idle();Unchanged();return;
            }
            throw new InvalidDataException($"Drag · {layout} · {name} · expected {code}");
        }
        void Release(int lane)=>Require(r.EndPixel(token,pane,At(lane)),"matching release");
        void Finish(int count){
            Idle();
            var after=doc.View;
            TargetHash=after.Key.Hash;
            Require(TargetHash!=start.Key.Hash&&Key.Revision==start.Key.Revision+1&&
                after.UndoCount==start.UndoCount+1&&after.RedoCount==0&&
                doc.History()[^1].Changes.Length==count&&Edit.Selection.IsEmpty,"one group");
            Require(doc.Meter==(meter.Builds+1,meter.Reads+1),"one build and readback");
            Require(!r.EndPixel(token,pane,At(2))&&ReferenceEquals(after,doc.View),"duplicate up ignored");
            var bytes=doc.Snapshot(Key);
            Require(LabFiles.Digest(bytes)==TargetHash,"committed digest");
            DeskSeeds.Verify(layout,bytes);
            Edit.Undo();undoHash=Key.Hash;
            Require(undoHash==start.Key.Hash&&Edit.Selection.IsEmpty&&doc.View.RedoCount==1,"exact undo");
            Edit.Redo();redoHash=Key.Hash;
            Require(redoHash==TargetHash&&Edit.Selection.IsEmpty&&doc.View.RedoCount==0&&
                doc.Snapshot(Key).AsSpan().SequenceEqual(bytes),"exact redo");
            Require(doc.Meter==(meter.Builds+3,meter.Reads+3),"history build and readback");
        }

        internal void Run(){
            switch(name){
                case "box":Group();return;
                case "read-only":case "mixed":case "tail":Protected();return;
                case "existing-N":case "forbidden-N":ExistingN();return;
                case "place":case "width":case "erase":OtherTool();return;
            }
            Add(0);Add(1,Variant.ExUp);
            if(name is "bad-end" or "bad-direct-end"){
                Add(7,Variant.Damage);Edit.Undo();
                Require(doc.View.RedoCount==1,"pre-existing redo");
            }
            if(name=="chart"){
                Freeze();token=r.Begin(Key,new(tick,0));
                Require(r.Update(token,new(tick,1))&&r.Captured&&Edit.Preview.IsEmpty&&
                    r.DragBlockReason!=null,"chart-space motion");
                firstReason=r.DragBlockReason;Blocks++;
                Unchanged();
                Require(r.End(token,new(tick,2))&&Note(first).X==2,"chart-space release");
                Finish(1);return;
            }
            offset=5;
            Start(0);
            if(name=="click"){Release(0);Unchanged();Idle();return;}
            if(name is "bad-end" or "bad-direct-end" or "return"){
                Require(r.UpdatePixel(token,pane,At(3))&&Edit.Preview.Single().After?.X==3,
                    "previously valid preview");
                Unchanged();
            }
            if(name is not ("direct" or "bad-direct-end"))Block(1,1);
            switch(name){
                case "cross":
                    Block(1,1);
                    Require(!r.EndPixel(token+1,pane,At(2))&&r.Captured&&r.DragBlockReason!=null,
                        "wrong token leaves held collision unchanged");
                    Require(r.UpdatePixel(token,pane,At(2))&&r.DragBlockReason==null&&
                        Edit.Preview.Single().After==new Shape(Variant.FlickAuto,tick,2,1),"preview restored");
                    Unchanged();break;
                case "return":
                    Release(0);Unchanged();Idle();return;
                case "bad-end":case "bad-direct-end":
                    Reject(Collision,()=>r.EndPixel(token,pane,At(1)));
                    Require(!r.EndPixel(token,pane,At(3))&&doc.View.RedoCount==1,"no stale commit, redo preserved");
                    return;
                case "escape":case "lost":case "blur":case "view":case "selection":case "bounds":case "stale":
                    Interrupt();return;
            }
            Release(2);
            Require(Note(first)==new Shape(Variant.FlickAuto,tick,2,1)&&
                Note(first+1)==new Shape(Variant.ExUp,tick,1,1),"exact X0 to X2, X1 unchanged");
            Finish(1);
        }

        void Interrupt(){
            switch(name){
                case "escape":Require(r.KeyDown(Key,new("Escape")),"escape handled");break;
                case "lost":r.LoseCapture(token);break;
                case "blur":r.Context(EditMode.Unfocused);r.Context(EditMode.Canvas);break;
                case "view":Require(!r.EndPixel(token,pane.Scroll(120),At(2)),"changed pane");break;
                case "selection":Edit.Select(first+1);break;
                case "bounds":Reject("BOUNDS",()=>r.UpdatePixel(token,pane,new(double.NaN,At(1).Y)));break;
                case "stale":
                    var other=new Controller(doc);
                    other.Add(new Shape(Variant.Damage,tick,5,1));
                    Require(Key.Revision==start.Key.Revision+1&&Note(first).X==0,"independent revision");
                    var fresh=doc.View;
                    Require(!r.EndPixel(token,pane,At(2))&&ReferenceEquals(fresh,doc.View)&&
                        Edit.Selection.IsEmpty,"stale drag invalidated");
                    Idle();return;
            }
            Require(!r.EndPixel(token,pane,At(2)),"late release ignored");
            Idle();Unchanged();
        }
        void Group(){
            Add(0);Add(1,Variant.ExUp);Add(2,Variant.Damage);
            Tool("selection.box");
            long box=r.BeginPixel(Key,pane,At(0,-16));
            Require(box>0&&r.UpdatePixel(box,pane,At(1,16))&&r.EndPixel(box,pane,At(1,16))&&
                Edit.Selection.SequenceEqual(new[]{first,first+1}),"select adjacent pair");
            Tool("tools.select");
            offset=-5;
            Start(1);Block(2,2);Block(3,2);
            Require(r.UpdatePixel(token,pane,At(4))&&Edit.Preview.Length==2&&r.DragBlockReason==null,
                "group can continue across obstacle");
            Unchanged();Release(4);
            Require(Note(first).X==3&&Note(first+1).X==4&&Note(first+2).X==2&&
                Note(first).Tick==tick&&Note(first+1).Tick==tick,"grab second item, preserve offsets");
            Finish(2);
        }
        void Protected(){
            int index=name=="tail"?first-1:0;
            var locked=doc.View.Items[index];
            Require(locked.Tick==tick&&locked.Reference==null&&locked.X==2&&locked.Width==4,"read-only witness");
            Add(0);
            if(name=="mixed"){
                Edit.Select(first,index);Start(0);
                Reject("PROTECTED",()=>r.UpdatePixel(token,pane,At(1)));
                Require(Edit.Selection.Length==2,"mixed selection retained");return;
            }
            Start(0);Block(2,2);Block(5,5);Release(6);
            Require(Note(first).X==6&&doc.View.Items[index]==locked,"preserve locked row, allow shared edge");
            Finish(1);
        }
        void ExistingN(){
            var n=Note(2);
            Require(n==new Shape(Variant.Flick,tick,10,4),"existing FLICK N");
            Add(8,Variant.Damage);
            Start(11);Block(9,8);
            if(name=="forbidden-N"){
                Reject("N_EXISTING",()=>r.UpdatePixel(token,pane,At(5,120)));
                Require(!r.EndPixel(token,pane,At(5))&&Note(2)==n,"no time or direction change");return;
            }
            Release(5);
            Require(Note(2)==(n with{X=4}),"N moves only in X");
            Finish(1);
        }
        void OtherTool(){
            Tool("tools."+name);
            if(name=="place"){
                Add(1,Variant.ExUp);Freeze();
                Reject(Collision,()=>r.BeginPixel(Key,pane,At(1)));
                Start(0);Block(1,1);Release(2);
                Require(Note(first+1)==new Shape(Variant.FlickAuto,tick,2,1),"placement at release only");
                Finish(1);return;
            }
            Add(0);Add(2,Variant.ExUp);Start(0);
            if(name=="erase"){
                Require(!r.UpdatePixel(token,pane,At(2))&&!r.EndPixel(token,pane,At(0)),
                    "eraser cannot retarget");
                Idle();Unchanged();return;
            }
            Block(2,2);Release(1);
            Require(Note(first).Width==2&&Note(first+1).X==2,"width ends at shared edge");
            Finish(1);
        }
    }
}
