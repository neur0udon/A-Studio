using System.Diagnostics;
using System.IO;
namespace AStudio;

// Headless exercise of the actual desk store, controller and viewport.
// A page is one 1920-tick block with 64 physical notes at a 30-tick interval.
internal static class DeskStress
{
    const int Seed=39, Pages=8, Size=64, Count=Pages*Size, Passes=64;
    const long First=24000, Step=30, PageTicks=Size*Step;
    static readonly string[] Layouts=["B","T","G"];
    static readonly double[] Scales=[1,1.25,1.5,2];

    static void Need(bool ok,string check){
        if(!ok)throw new InvalidDataException("DeskStress · "+check);
    }
    static Shape Note(int track,int index,bool turned){
        Variant kind=(index%4) switch {
            0=>Variant.ExUp,1=>Variant.Damage,2=>Variant.ExDown,
            _=>!turned?Variant.FlickAuto:index%8==3?Variant.FlickLeft:Variant.FlickRight
        };
        return new(kind,First+Step*index,1+(index*7+track*3)%10,2+index%3);
    }

    static string Build(int track,Document doc){
        var ui=new Controller(doc);
        var origin=doc.View;
        Need(origin.Layout==Layouts[track]&&origin.Items.Length==Seed&&origin.Key.Revision==0&&
             doc.SourceHash==LabFiles.SeedHash(origin.Layout),"fixed input");
        var hashes=new List<string>{origin.Key.Hash};
        for(int page=0;page<Pages;page++){
            var ops=Enumerable.Range(page*Size,Size).Select(i=>Op.Add(Note(track,i,false))).ToArray();
            doc.Apply(doc.View.Key,ops);
            hashes.Add(doc.View.Key.Hash);
        }
        for(int side=0;side<2;side++){
            var selected=Enumerable.Range(0,Count).Where(i=>i%8==3+side*4).Select(i=>Seed+i).ToArray();
            var f=doc.View;
            Need(selected.All(i=>f.Items[i].Reference?.Short.Kind==Variant.FlickAuto),"A before direction");
            ui.Select(selected);
            ui.Turn(side==0?Variant.FlickLeft:Variant.FlickRight);
            hashes.Add(doc.View.Key.Hash);
        }
        for(int i=hashes.Count-2;i>=0;i--){
            ui.Undo();Need(doc.View.Key.Hash==hashes[i],"rewind hash");
        }
        Need(!doc.View.Dirty&&doc.Snapshot(doc.View.Key).AsSpan().SequenceEqual(LabFiles.Source(Layouts[track])),
             "complete rewind to original bytes");
        for(int i=1;i<hashes.Count;i++){
            ui.Redo();Need(doc.View.Key.Hash==hashes[i],"redo hash");
        }
        var full=doc.View;
        ui.Box(First,First+Count*Step,0,16);
        Need(ui.Selection.Length==Count,"box");
        ui.PreviewMove(0,1);
        Need(ReferenceEquals(full,doc.View)&&ui.Preview.Length==Count,"isolated group preview");
        ui.Commit();
        var moved=doc.View;
        for(int n=0;n<Count;n++){
            var note=Note(track,n,true);
            Need(full.Items[Seed+n].Reference?.Short==note&&
                 moved.Items[Seed+n].Reference?.Short==(note with{X=note.X+1}),"bulk movement");
        }
        ui.Undo();
        Need(doc.View.Key.Hash==hashes[^1]&&doc.View.UndoCount==10&&doc.View.RedoCount==1&&
             doc.View.Key.Revision==32&&doc.Meter==(32,32),"undo before save");
        return moved.Key.Hash;
    }

    static void Stale(Viewport view,Frame foreign){
        try{_ = view.Visible(foreign).Length;}
        catch(ChartEditException e)when(e.Code=="STALE"){return;}
        throw new InvalidDataException("DeskStress · stale viewport accepted");
    }
    static Viewport Visit(int track,int page,int pass,Viewport view,Frame f){
        double scale=Scales[(pass+page+track)%Scales.Length];
        double origin=First+page*PageTicks-Step/2;
        view=view.Scroll(origin-view.Origin).Resize(1280*scale,800*scale,scale);
        var records=view.Visible(f);
        Need(records.Length==Size&&records[0].Index==Seed+page*Size&&
             records[^1].Index==Seed+(page+1)*Size-1,"page boundaries");
        int offset=(pass*13+page*7+track*5)%Size;
        var item=records[offset];
        Need(item.Index==Seed+page*Size+offset,"stable physical index");
        var point=new ChartPoint(item.Tick,item.X+item.Width-1);
        var pixel=view.Project(point);
        Need(view.Hit(f,pixel)==point && view.Point(pixel)==point,"hit target");
        double factor=(pass&1)==0?2:4;
        var zoom=view.Zoom(factor,pixel.Y);
        var exact=zoom.RecordsAt(f,item.Tick);
        Need(exact.Length==1&&ReferenceEquals(exact[0],item)&&zoom.Hit(f,pixel)==point&&
             Math.Abs(zoom.Tick(pixel.Y)-item.Tick)<1e-6,"zoom anchor");
        var back=zoom.Zoom(1/factor,pixel.Y);
        Need(Math.Abs(back.Origin-origin)<1e-6&&Math.Abs(back.Range-PageTicks)<1e-6&&
             back.Point(pixel)==point&&back.Lines(4).Any(),"inverse and meter");
        return back;
    }
    static long Heap(){
        GC.Collect(GC.MaxGeneration,GCCollectionMode.Forced,blocking:true,compacting:false);
        return GC.GetTotalMemory(false);
    }
    static object Tour(Document[] docs,Viewport[] views){
        var frames=docs.Select(d=>d.View).ToArray();
        var elapsed=new long[Pages*Passes*Layouts.Length];
        var heap=new long[5];
        int i=0;
        long allocated=0;
        for(int track=0;track<views.Length;track++){
            Stale(views[track],frames[(track+1)%views.Length]);
            views[track]=Visit(track,0,0,views[track],frames[track]);
        }
        heap[0]=Heap();
        // Each page receives every local offset once, interleaved across all three tracks.
        for(int pass=0;pass<Passes;pass++){
            for(int index=0;index<Pages;index++){
                for(int t=0;t<docs.Length;t++){
                    int page=(index*3+pass+t)%Pages;
                    long bytes=GC.GetAllocatedBytesForCurrentThread();
                    long start=Stopwatch.GetTimestamp();
                    views[t]=Visit(t,page,pass,views[t],frames[t]);
                    elapsed[i++]=Stopwatch.GetElapsedTime(start).Ticks;
                    allocated+=GC.GetAllocatedBytesForCurrentThread()-bytes;
                }
            }
            if((pass+1)%16==0)heap[(pass+1)/16]=Heap();
        }
        for(int t=0;t<docs.Length;t++)
            Need(ReferenceEquals(docs[t].View,frames[t])&&docs[t].Meter==(32,32),"navigation changed chart");
        Need(i==elapsed.Length,"visit count");
        var sorted=elapsed.Order().ToArray();
        double P(int percent)=>sorted[(percent*i+99)/100-1]/10000.0;
        return new{visits=i,zoomOperations=2*i,dpiScales=Scales,visitsPerPage=Passes,
            p50Ms=P(50),p95Ms=P(95),p99Ms=P(99),maxMs=P(100),visitTicks100ns=elapsed,
            allocatedBytes=allocated,managedAfterGC=heap,heapDelta=heap[^1]-heap[0],
            navigationBuilds=0,navigationReads=0};
    }

    // Match Vault's canonical journal, so the report can be checked against disk.
    static readonly JsonSerializerOptions LogFormat=new(){
        Converters={new System.Text.Json.Serialization.JsonStringEnumConverter<Variant>(allowIntegerValues:false)}
    };
    static string LogHash(Document d)=>LabFiles.Digest(JsonSerializer.SerializeToUtf8Bytes(d.History(),LogFormat));
    static void CheckReload(Document d,int t,Guid previous,int rev,byte[] bytes,string logHash){
        var f=d.View;
        Need(f.Layout==Layouts[t]&&f.Key.Document!=previous&&f.Key.Revision==rev&&
             f.UndoCount==10&&f.RedoCount==1&&!f.Dirty&&f.Items.Length==Seed+Count&&
             f.Key.Hash==LabFiles.Digest(bytes)&&d.Snapshot(f.Key).AsSpan().SequenceEqual(bytes)&&
             LogHash(d)==logHash,"reopen "+Layouts[t]);
    }
    internal static void Test(string directory){
        long start=Stopwatch.GetTimestamp();
        LabFiles.GuardFolder(directory);
        string path=Path.Combine(directory,"session");
        string report=Path.Combine(directory,"stress.json");
        Need(!Path.Exists(path)&&!Path.Exists(report),"fresh directory");
        Directory.CreateDirectory(path);
        var ids=new Guid[3];
        var bytes=new byte[3][];
        var moved=new string[3];
        var logs=new string[3];
        object tour;
        Viewport[] views;
        using(var store=new DeskStore(path)){
            var docs=Layouts.Select(layout=>store.Open(layout)).ToArray();
            for(int t=0;t<3;t++){
                moved[t]=Build(t,docs[t]);
                bytes[t]=docs[t].Snapshot(docs[t].View.Key);
                ids[t]=docs[t].View.Key.Document;
                logs[t]=LogHash(docs[t]);
            }
            Need(ids.Distinct().Count()==3,"separate document identities");
            views=docs.Select(d=>new Viewport(d,1280,800,1,0,PageTicks)).ToArray();
            tour=Tour(docs,views);
            Need(store.HasUnsaved,"pending first save");
            store.SaveAll();
            Need(!store.HasUnsaved&&docs.All(d=>!d.View.Dirty),"first durable save");
        }
        using(var store=new DeskStore(path)){
            for(int t=0;t<3;t++){
                var d=store.Open(Layouts[t]);
                CheckReload(d,t,ids[t],32,bytes[t],logs[t]);
                Stale(views[t],d.View);
                ids[t]=d.View.Key.Document;
                d.Redo(d.View.Key);
                Need(d.View.Key.Hash==moved[t]&&d.View.Dirty&&d.View.RedoCount==0,"redo after restart");
                d.Undo(d.View.Key);
                Need(!d.View.Dirty&&d.View.Key.Hash==LabFiles.Digest(bytes[t]),"return to saved content");
                logs[t]=LogHash(d);
            }
            // Content is clean but the two history operations must also reach disk.
            Need(store.HasUnsaved,"pending same-content revisions");
            store.SaveAll();
            Need(!store.HasUnsaved,"durable history-only save");
        }
        var layouts=new List<object>();
        using(var store=new DeskStore(path)){
            for(int t=0;t<3;t++){
                var d=store.Open(Layouts[t]);
                CheckReload(d,t,ids[t],34,bytes[t],logs[t]);
                var f=d.View;
                layouts.Add(new{layout=Layouts[t],items=f.Items.Length,placed=Count,groups=Pages,
                    source=d.SourceHash,hash=f.Key.Hash,shifted=moved[t],history=logs[t],revision=f.Key.Revision,
                    undo=f.UndoCount,redo=f.RedoCount,dirty=f.Dirty});
            }
        }
        LabFiles.Write(report,new{verdict="PASS",production="LOCKED",formalCells=0,layouts,tour,
            saves=2,reopens=2,staleViewsRejected=6,elapsedMs=Stopwatch.GetElapsedTime(start).TotalMilliseconds});
    }
}
