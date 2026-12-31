using System.Diagnostics;
namespace AStudio;
internal static class LocateTrials {
    static void Check(bool value,string id){
        if(!value)throw new InvalidDataException("locator "+id);
    }
    internal static void ReadWorkspace(){
        var path=Path.Combine(DeskProgram.Data,"store");
        string lab=Path.Combine(DeskProgram.Data,"transfer");
        if(!File.Exists(Path.Combine(lab,"phase-4.json"))||!File.Exists(Path.Combine(path,"desk.lock")))
            throw new InvalidOperationException("Missing isolated transfer trials");
        var tracks=new List<object>();int searches=0,picks=0;
        using var store=new DeskStore(path);
        var s=new DeskSession(store,new DeskPrefs(Path.Combine(lab,"prefs")));
        foreach(var key in new[]{"B","T","G"}.Concat(DeskSeeds.Names)){
            if(key!="B")s.Switch(key);
            var doc=s.Doc;var f=doc.View;var token=f.Key;
            Check(token.Revision==(key=="B"?7:14)&&s.Location==null&&s.Pin==null&&!f.Dirty,"restart");
            var io=doc.Meter;var locator=s.Index();var control=s.Router.Control;
            Check(locator.Materialized==0&&ReferenceEquals(locator,s.Index()),"cache reuse");
            var maps=new Dictionary<string,long[]>();
            foreach(var kind in Enum.GetValues<LocateKind>()){
                var list=new List<long>();
                try{
                    var x=locator.Find(token,kind,Traverse.First,0);
                    for(int i=0;i<x.Total;i++){
                        Check(x.Ordinal==i+1&&!x.Wrapped&&x.Total<=f.Items.Length,"ascending");
                        var prev=locator.Find(token,kind,Traverse.Previous,x.Tick);
                        Check(prev.Wrapped==(i==0)&&(i==0||prev.Tick==list[i-1]),"prev");
                        list.Add(x.Tick);searches+=2;
                        x=locator.Find(token,kind,Traverse.Next,x.Tick);
                    }
                    Check(x.Tick==list[0]&&x.Ordinal==1&&x.Wrapped,"next loop");
                    var last=locator.Find(token,kind,Traverse.Last,0);searches+=2;
                    Check(last.Tick==list[^1]&&last.Ordinal==last.Total&&!last.Wrapped,"last");
                    Check(locator.Find(token,kind,Traverse.Previous,list[0]).Tick==last.Tick,"prev loop");
                }catch(ChartEditException e)when(list.Count==0&&e.Code=="MISS"){}
                maps.Add(kind.ToString(),list.ToArray());
            }
            var all=new List<object>();
            foreach(long tick in maps["Any"]){
                s.LocatedAt(tick);
                int count=s.SelectAtLocation(token,tick);picks++;
                int[] ids=control.Selection.ToArray();
                var expected=f.Items.Where(n=>n.Tick==tick).OrderBy(n=>n.X).ThenBy(n=>n.Index).Select(n=>n.Index);
                Check(ids.Length==count&&ids.SequenceEqual(expected),"all at tick");
                all.Add(new{tick,ids,blocked=control.Blocked.Length});
            }
            Check(locator.Materialized==8&&!s.HasUnsaved&&ReferenceEquals(f,doc.View)&&io==doc.Meter,"readonly");
            tracks.Add(new{key,token.Hash,token.Revision,token.Document,maps,all});
        }
        LabFiles.Write(Path.Combine(DeskProgram.Results,"locate.json"),new{
            verdict="PASS",production="LOCKED",formalCells=0,phaseB=false,merge=false,
            gui=false,audio=false,previous=LabFiles.Digest(File.ReadAllBytes(Path.Combine(lab,"phase-4.json"))),
            pid=Environment.ProcessId,start=Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks,
            searches,picks,tracks});
    }
    internal static void Edges(){
        var failures=new List<object>();var parsed=new List<object>();
        void Reject(string id,string code,Action action){
            try{action();}catch(ChartEditException e)when(e.Code==code){failures.Add(new{id,code});return;}
            throw new InvalidDataException("expect "+id+" "+code);
        }
        void Good(string text,long? start,long tick,int? lane){
            Check(Located.Parse(text,start)==new Located(tick,lane),text);
            parsed.Add(new{text,start,tick,lane});
        }
        Good("0",null,0,null);Good("1000000000@15",null,1_000_000_000,15);
        Good(" +120@05 ",24000,24120,5);Good("-11",24011,24000,null);
        Good("0000123@00",null,123,0);Good("-0@2",0,0,2);Good("+0",1_000_000_000,1_000_000_000,null);
        Good("123@4",null,123,4);Good("24120@0",null,24120,0);
        foreach(var text in new[]{""," ","1.2","1e3","1,000","0xFF","-","+", "½","--1","120  @2","３","42\n0","00000000001","18446744073709551616"})
            Reject("tick-"+text,"TICK",()=>Located.Parse(text,0));
        foreach(var text in new[]{"42@16","42@-1","42@000","42@+1","42@","42@@5","42@ 1","42@1.5"})
            Reject("lane-"+text,"LANE",()=>Located.Parse(text,0));
        Reject("negative","BOUNDS",()=>Located.Parse("-1",0));
        Reject("upper limit","BOUNDS",()=>Located.Parse("+1",1_000_000_000));
        Reject("beyond","BOUNDS",()=>Located.Parse("1000000001",0));
        Reject("no reference","ORIGIN",()=>Located.Parse("+5",null));
        var root=DeskProgram.Child(DeskProgram.Data,"locate-edge",true);
        using var store=new DeskStore(DeskProgram.Child(root,"store",true));
        var s=new DeskSession(store,new DeskPrefs(DeskProgram.Child(root,"prefs",true)));
        var d=s.Doc;var c=s.Router.Control;var original=d.View.Key;
        var idx=s.Index();
        Reject("no chord","MISS",()=>idx.Find(original,LocateKind.Chord,Traverse.Next,0));
        c.Add(new(Variant.ExUp,30123,6,1));c.Add(new(Variant.FlickAuto,30123,2,4));
        var hot=d.View.Key;
        Reject("old revision","STALE",()=>idx.At(hot,30123));
        idx=s.Index();s.PinPlacement(new(30123,4));
        Check(s.Location==30123&&s.SelectAtLocation(hot,30123)==2&&c.Selection.SequenceEqual(new[]{40,39}),"landing order");
        Reject("empty tick","MISS",()=>s.SelectAtLocation(hot,30124));
        Check(c.Selection.Length==2,"no implicit clear");
        var clip=s.FreezeSelection(hot);
        var place=Located.Parse("+77@08",s.Location);
        s.PinPlacement(new(place.Tick,place.Lane!.Value));
        var preview=s.PreviewClip(hot,s.Pin!.Value,false);
        s.Navigate(new(30000,4),false);
        Check(s.Pin==null&&s.Location==30000&&c.Pattern==null,"plain navigation releases old destination");
        s.Navigate(new(place.Tick,place.Lane.Value),true);
        preview=s.PreviewClip(hot,s.Pin!.Value,false);
        Check(preview.Rows.Select(r=>r.After!.X).SequenceEqual(new[]{12,8}),"box anchor plus offset");
        s.ApplyClip(preview);
        var repeated=d.View.Key;
        Check(s.Pin==null&&s.Location==null&&s.Index().Find(repeated,LocateKind.Mixed,Traverse.Next,30123).Tick==30200,"exact anchor");
        c.Undo();Check(d.View.Key.Hash==hot.Hash,"same bytes");
        Reject("same hash","STALE",()=>idx.At(d.View.Key,30123));
        c.Redo();c.Clear();
        var router=s.Router;var frame=d.View;
        Check(router.Button(frame.Key,"tools.select"),"select tool");
        var token=router.Begin(frame.Key,new(30123,6));
        Reject("busy","CAPTURE",()=>s.SelectAtLocation(frame.Key,30123));
        router.LoseCapture(token);
        s.LocatedAt(30123);idx=s.Index();s.Switch("T11-E");
        Reject("another document","STALE",()=>idx.At(s.Doc.View.Key,30123));
        Check(s.Location==null&&s.Clip==clip,"clear only navigation");
        Check(s.SelectAtLocation(s.Doc.View.Key,14400)==1&&s.Router.Control.Blocked.Length==1,"readonly selection");
        Reject("protected","PROTECTED",()=>s.FreezeSelection(s.Doc.View.Key));
        Check(s.Clip==clip,"failed copy");
        var bulk=new Document(DeskSeeds.Open("B"));
        int count=4096;
        // Deliberately scramble times without changing physical append order.
        for(int page=0;page<8;page++)bulk.Apply(bulk.View.Key,Enumerable.Range(page*512,512).Select(i=>
            Op.Add(new Shape(i%2==0?Variant.ExUp:Variant.Damage,48000L+((i/2)*721%2048)*17,i%2,1))).ToArray());
        var stop=Stopwatch.StartNew();var mass=bulk.View;var meter=bulk.Meter;var index=new Locator(mass);
        var tick0=48000L;long searches=0;
        for(int run=0;run<16;run++)for(int i=0;i<2048;i++){
            long t=tick0+i*17;
            var next=index.Find(mass.Key,LocateKind.Mixed,Traverse.Next,t-1);
            var prev=index.Find(mass.Key,LocateKind.Chord,Traverse.Previous,t+1);
            Check(next.Tick==t&&prev.Tick==t&&next.Ordinal==i+1&&prev.Total==2048&&!next.Wrapped&&!prev.Wrapped,"bulk");
            searches+=2;
        }
        stop.Stop();
        Check(index.Materialized==2&&ReferenceEquals(mass,bulk.View)&&meter==bulk.Meter,"no editing");
        LabFiles.Write(Path.Combine(DeskProgram.Results,"locate-edges.json"),new{
            verdict="PASS",production="LOCKED",formalCells=0,phaseB=false,merge=false,gui=false,audio=false,
            parsed,failures,count,groups=2048,searches,milliseconds=stop.ElapsedMilliseconds});
    }
}
