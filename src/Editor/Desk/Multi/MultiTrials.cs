using System.Diagnostics;
namespace AStudio;

// This runs in the actual desktop host. Each phase reopens the previous work
// in a fresh process, using the normal controller, vault and export paths.
internal static class MultiTrials
{
    const long Beat=18600;
    static readonly int[] Starts=[0,6,13,18,23];
    static void Need(bool ok,string reason){
        if(!ok)throw new InvalidDataException("MultiTrials "+reason);
    }

    static int Geometry(){
        int pairs=0;
        for(int x=0;x<16;x++)
        for(int w=1;w<=16-x;w++)
        for(int y=0;y<16;y++)
        for(int v=1;v<=16-y;v++){
            bool hit=x<y+v && y<x+w;
            var items=new Item[]{new(0,Beat,x,w,"test","source",null,"fixed")};
            Need(LaneClaims.Free(items,y,v)!=hit,"preview pair");
            var claims=new LaneClaims();
            claims.Reserve(new(Variant.Damage,Beat,y,v));
            claims.Check(Beat+1,x,w);
            bool refused=false;
            try{claims.Check(Beat,x,w);}
            catch(ChartEditException e)when(e.Code=="LANE_OVERLAP"){refused=true;}
            Need(refused==hit,"commit pair");
            var overlap=LaneClaims.Overlaps([new(Beat,x,w,null),new(Beat,y,v,null),new(Beat+1,x,w,null)]);
            Need(overlap.SequenceEqual(new[]{hit,hit,false}),"projection pair");
            pairs++;
        }
        return pairs;
    }

    internal static void Run(string folder,int phase){
        string Log(int i)=>Path.Combine(folder,$"phase-{i}.json");
        Need(!File.Exists(Log(phase))&&(phase==1||File.Exists(Log(phase-1))),"phase order");
        var previous=phase==1?null:LabFiles.Digest(File.ReadAllBytes(Log(phase-1)));
        var root=DeskProgram.Child(folder,"store",phase==1);
        var output=DeskProgram.Child(folder,"exports",phase==1);
        int pairs=phase==1?Geometry():0;
        using var store=new DeskStore(root);
        var states=new List<object>();
        var refused=new List<object>();
        string[] tracks=["B","T","G",..DeskSeeds.Names];
        foreach(string track in tracks){
            var d=store.Open(track);
            var c=new Controller(d);
            byte[] origin=DeskSeeds.Open(track);
            int count=track.Length==1?39:40;
            long witness=track.Length==1?(track=="B"?2400:480):14400;
            void CheckSeed(){
                Need(d.Snapshot(d.View.Key).AsSpan().SequenceEqual(origin),track+" exact origin");
            }
            void Record(string action,bool export=true){
                var v=d.View;
                byte[] bytes=d.Snapshot(v.Key);
                DeskSeeds.Verify(track,bytes);
                Need(!v.Dirty && v.Layout==track[..1] && d.SourceHash==LabFiles.Digest(origin)
                    && v.Key.Hash==LabFiles.Digest(bytes)&&d.History().Length==v.Key.Revision,"lineage");
                var cold=new Document(bytes);
                Need(cold.View.Layout==v.Layout && cold.View.Items.Length==v.Items.Length &&
                    cold.View.Key.Hash==v.Key.Hash,"parse");
                foreach(var n in v.Items){
                    var actual=cold.View.Items[n.Index];
                    Need((n.Tick,n.X,n.Width,n.Reference?.Short,n.Block)==
                        (actual.Tick,actual.X,actual.Width,actual.Reference?.Short,actual.Block),"row mismatch");
                    if(n.Index<count)continue;
                    Need(n.Reference!=null,"lost short reference");
                    foreach(var z in v.Items)
                        if(n.Index!=z.Index&&n.Tick==z.Tick)
                            Need(n.X>=z.X+z.Width||z.X>=n.X+n.Width,"physical overlap");
                }
                var path=export?DeskExports.Save(d,output):null;
                if(path!=null)Need(File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes),track+" export");
                states.Add(new{track,action,revision=v.Key.Revision,document=v.Key.Document,sha=v.Key.Hash,
                    undo=v.UndoCount,redo=v.RedoCount,items=v.Items.Length,chart=Path.GetFileName(path)});
            }
            void Step(string name,Action act){
                int before=d.View.Key.Revision;
                act();
                Need(d.View.Key.Revision==before+1,track+" revision "+name);
                store.Save(track);
                Record(name);
            }
            void Deny(string operation,Action act,string code="LANE_OVERLAP"){
                var v=d.View;var before=c.Selection;
                try{act();}
                catch(ChartEditException ex)when(ex.Code==code){
                    Need(ReferenceEquals(v,d.View)&&c.Selection.SequenceEqual(before)&&c.Preview.IsEmpty&&
                        d.History().Length==v.Key.Revision&&LabFiles.Digest(d.Snapshot(v.Key))==v.Key.Hash,"atomic rejection");
                    refused.Add(new{track,operation,code,revision=v.Key.Revision});return;
                }
                throw new InvalidDataException("unblocked "+track+" "+operation);
            }
            void Place(Variant kind,int x,int width){
                var router=new InputRouter(d);
                var pane=new Viewport(d,1120,740,1,15360,3840);
                var v=d.View;
                router.Configure(kind,width,4);
                Need(router.Button(v.Key,"tools.place"),"place tool");
                var p=pane.Project(new(Beat,x));
                Need(LaneClaims.Free(pane.RecordsAt(v,Beat),x,width),"red preview");
                var id=router.BeginPixel(v.Key,pane,p);
                Need(id>0&&router.Control.Preview.Single().After==new Shape(kind,Beat,x,width),"pixel target");
                Need(router.EndPixel(id,pane,p),"end pointer");
            }
            Need(d.View.Key.Revision==Starts[phase-1],track+" reopen revision");
            Record("open",phase==1);
            if(phase==1){
                Step("flick0",()=>Place(Variant.FlickAuto,0,1));
                Step("flick2",()=>Place(Variant.FlickAuto,2,1));
                Step("ex1",()=>Place(Variant.ExUp,1,1));
                Step("damage3",()=>Place(Variant.Damage,3,3));
                var v=d.View;
                var pane=new Viewport(d,1120,740,1,15360,3840);
                for(int x=0;x<16;x++)for(int w=1;w<=16-x;w++){
                    var can=c.Can(v.Key,new(EditKind.Add,Beat,x,w,Variant.Damage));
                    Need(can.Enabled==(x>=6)&&LaneClaims.Free(pane.RecordsAt(v,Beat),x,w)==can.Enabled,"canvas parity");
                }
                Deny("same",()=>c.Add(new(Variant.FlickAuto,Beat,2,1)));
                Deny("partial",()=>c.Add(new(Variant.ExUp,Beat,5,3)));
                Deny("cover",()=>c.Add(new(Variant.Damage,Beat,0,16)));
                Deny("bounds",()=>c.Add(new(Variant.Damage,Beat,15,2)),"BOUNDS");
                Deny("kernelOccupied",()=>d.Apply(v.Key,Op.Add(new(Variant.Damage,Beat,2,2))));
                Deny("kernelPair",()=>d.Apply(v.Key,Op.Add(new(Variant.Damage,Beat,7,3)),
                    Op.Add(new(Variant.ExDown,Beat,9,2))));
                c.Hit(Beat,1);Need(c.Selection.Single()==count+2,"independent hit");
                Deny("laneMove",()=>c.Move(0,1));
                Deny("resize",()=>c.Width(2));
                c.Select(count,count+1,count+2,count+3);
                Deny("internalResize",()=>c.Width(3));
                c.Copy();
                Deny("paste",()=>c.Paste(Beat,5));
                Step("paste8",()=>c.Paste(Beat,8));
                c.Box(Beat,Beat+1,0,6);
                Need(c.Selection.SequenceEqual(new[]{count,count+2,count+1,count+3}),"box order");
                c.PreviewMove(0,1);
                Deny("dragIntoNeighbour",()=>c.PreviewMove(0,3));
                Deny("stalePreview",c.Commit,"PREVIEW");
                d.Inject(2);
                try{Deny("injected",()=>c.Move(0,1),"INJECTED");}finally{d.Inject(0);}
                Step("slide",()=>{c.PreviewMove(0,1);c.Commit();});
            }else if(phase==2){
                c.Box(Beat,Beat+1,8,16);
                Need(c.Selection.Length==4,"right chord");
                Step("later",()=>c.Move(480,0));
                c.Select(count);Step("left",()=>c.Turn(Variant.FlickLeft));
                c.Select(count+1);Step("right",()=>c.Turn(Variant.FlickRight));
                c.Select(count,count+1,count+2,count+3);
                Step("mirror",c.Mirror);
                c.Select(count+3);
                Step("narrow",()=>c.Width(2));
                c.Select(count+3);
                Deny("timeCollision",()=>c.Move(480,0));
                c.Select(count+2);
                Step("dropOne",c.Delete);
                Step("undo",c.Undo);
            }else if(phase==3){
                Need(d.View.RedoCount==1,"redo after open");
                Step("redo",c.Redo);
                Step("undo",c.Undo);
                c.Box(Beat,Beat+481,0,16);
                Need(c.Selection.Length==8,"two chords");
                Step("dropAll",c.Delete);
                CheckSeed();
                Deny("oldRedo",c.Redo,"HISTORY");
                Deny("witnessOverlap",()=>c.Add(new(Variant.ExUp,witness,5,2)));
                Step("beside",()=>c.Add(new(Variant.ExUp,witness,6,2)));
                var marker=d.View.Items[track.Length==1?0:39];
                Need(marker.Tick==witness && marker.X==2 && marker.Width==4,"witness");
                if(track.Length==1 || track[1]!='0'){
                    c.Select(marker.Index,count);
                    Deny("mixedReadOnly",c.Delete,"PROTECTED");
                }
                Step("undo",c.Undo);
                CheckSeed();
            }else if(phase==4){
                Step("redo",c.Redo);
                Step("undo",c.Undo);
                CheckSeed();
                Step("full16",()=>d.Apply(d.View.Key,Enumerable.Range(0,16)
                    .Select(x=>Op.Add(new Shape((x%3) switch{0=>Variant.FlickAuto,1=>Variant.ExUp,_=>Variant.Damage},Beat,x,1))).ToArray()));
                Deny("lastLane",()=>c.Add(new(Variant.ExUp,Beat,15,1)));
                Step("undo",c.Undo);
                CheckSeed();
                Step("redo",c.Redo);
            }else{
                for(int lane=0;lane<16;lane++){
                    c.Hit(Beat,lane);
                    Need(c.Selection.Single()==count+lane,"16 independent hits");
                }
                c.Box(Beat,Beat+1,0,16);
                Need(c.Selection.Length==16,"full box");
                Step("clear16",c.Delete);
                CheckSeed();
            }
        }
        Need(!store.HasUnsaved,"clean");
        LabFiles.Write(Log(phase),new{verdict="PASS",production="LOCKED",formalCells=0,merge=false,phaseB=false,
            phase,pid=Environment.ProcessId,start=Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks,
            previous,states,refused,pairs});
    }
}
