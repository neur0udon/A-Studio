using System.Diagnostics;
namespace AStudio;

// Four real process boundaries. Every operation goes through the normal
// controller, version store and application export path.
internal static class TailTrials
{
    static void Need(bool ok,string key){
        if(!ok)throw new InvalidDataException("TailTrials "+key);
    }
    static readonly int[] EntryRevision=[0,6,10,19];
    // Destructive variations exist in memory only. Exercise the same guard
    // used before publication and while recovering a committed generation.
    static string[] GuardChecks(string track,byte[] raw){
        var checks=new List<string>();
        var text=System.Text.Encoding.UTF8.GetString(raw);
        var start=text.LastIndexOf('\n',text.Length-2)+1;
        string row=text[start..^1], prior=text[..start];
        void Reject(string name,string sample){
            Need(sample!=text,"test stimulus "+name);
            try{DeskSeeds.Verify(track,System.Text.Encoding.UTF8.GetBytes(sample));}
            catch(InvalidDataException){checks.Add(name);return;}
            throw new InvalidDataException(track+" accepted "+name);
        }
        Reject("header",text.Replace("TITLE\t","TITLE\t!"));
        Reject("CRLF",text.Replace("\n","\r\n"));
        Reject("lostLF",text[..^1]);
        Reject("columns",prior+(track[0]=='T'?row[..^2]:row+"\t0")+"\n");
        var tokens=row.Split('\t');
        int tail=track.StartsWith("T11-",StringComparison.Ordinal)?10:9;
        tokens[tail]=tokens[tail]=="1"?"0":"1";
        Reject("value",prior+string.Join('\t',tokens)+"\n");
        if(track[1]!='0'){
            Reject("lost",prior);
            Reject("duplicate",text+row+"\n");
            Reject("relocated",prior+row.Replace("\t14400\t","\t14401\t")+"\n");
            var shadow=new Document(raw);
            var edit=new Controller(shadow);
            edit.Select(1,2,3);
            edit.Delete();
            Need(shadow.View.AppendBlock=="TAIL","no surviving editable template");
            var key=shadow.View.Key;
            try{edit.Add(new(Variant.ExUp,15360,2,4));}
            catch(ChartEditException e)when(e.Code=="TAIL"){
                Need(shadow.View.Key==key,"unwitnessed append");
                checks.Add("noTemplate");
            }
            Need(checks.Contains("noTemplate"),"protected template");
        }
        return checks.ToArray();
    }
    internal static void Run(string folder,int phase){
        string Log(int i)=>Path.Combine(folder,$"phase-{i}.json");
        Need(!File.Exists(Log(phase))&&(phase==1||File.Exists(Log(phase-1))),"phase order");
        var previous=phase==1?null:LabFiles.Digest(File.ReadAllBytes(Log(phase-1)));
        var root=DeskProgram.Child(folder,"store",phase==1);
        var output=DeskProgram.Child(folder,"exports",phase==1);
        using var store=new DeskStore(root);
        var states=new List<object>();
        var refused=new List<object>();
        var guardChecks=new Dictionary<string,string[]>();
        foreach(var track in DeskSeeds.Names){
            var d=store.Open(track);
            var ctl=new Controller(d);
            var origin=DeskSeeds.Open(track);
            if(phase==1)guardChecks.Add(track,GuardChecks(track,origin));
            bool locked=track[1]!='0';
            void Record(string action,bool export=true){
                var v=d.View;
                var bytes=d.Snapshot(v.Key);
                DeskSeeds.Verify(track,bytes);
                var marker=v.Items.Single(i=>i.Tick==14400);
                Need(v.Layout==track[..1]&&!v.Dirty&&v.Key.Hash==LabFiles.Digest(bytes)&&
                    (marker.Reference==null)==locked&&marker.X==2&&marker.Width==4,track+" protected");
                Need(d.History().Length==v.Key.Revision,track+" history");
                var roundtrip=new Document(bytes);
                Need(roundtrip.View.Layout==v.Layout&&roundtrip.View.Key.Hash==v.Key.Hash&&
                    roundtrip.View.Items[marker.Index].Block==marker.Block,track+" parse");
                var path=export?DeskExports.Save(d,output):null;
                if(path!=null)Need(File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes),track+" export");
                states.Add(new{track,action,revision=v.Key.Revision,document=v.Key.Document,sha=v.Key.Hash,
                    undo=v.UndoCount,redo=v.RedoCount,marker=marker.Index,locked,chart=Path.GetFileName(path)});
            }
            void Block(string cmd,Action action,string code="PROTECTED"){
                var keep=d.View;
                try{action();}
                catch(ChartEditException ex)when(ex.Code==code){
                    Need(ReferenceEquals(keep,d.View)&&d.History().Length==keep.Key.Revision,"refusal");
                    refused.Add(new{track,cmd,code});return;
                }
                throw new InvalidDataException("unblocked "+track+" "+cmd);
            }
            void Step(string name,Action act){
                var before=d.View;
                act();
                Need(d.View.Key.Revision==before.Key.Revision+1,track+" revision "+name);
                store.Save(track);
                Record(name);
            }
            Need(d.View.Key.Revision==EntryRevision[phase-1]&&d.SourceHash==LabFiles.Digest(origin),track+" restart");
            Record("open",phase==1);
            if(locked){
                int index=d.View.Items.Single(x=>x.Tick==14400).Index;
                ctl.Select(index);
                Block("move",()=>ctl.Move(0,1));
                Block("width",()=>ctl.Width(5));
                Block("copy",ctl.Copy);
                Block("drop",ctl.Delete);
                ctl.Select(1,index);
                Block("mixed",()=>ctl.Move(0,1));
                ctl.Select();
            }
            if(phase==1){
                Block("overlap",()=>ctl.Add(new(Variant.ExUp,14400,5,4)),"LANE_OVERLAP");
                Step("add",()=>ctl.Add(new(Variant.ExUp,15360,2,4)));
                Step("move",()=>{ctl.Select(40);ctl.Move(0,6);});
                Step("undo",ctl.Undo);
                Step("redo",ctl.Redo);
                Step("dropEarlier",()=>{ctl.Select(1);ctl.Delete();});
                Need(d.View.Items[38].Tick==14400,track+" marker shifted");
                Step("undo",ctl.Undo);
            }else if(phase==2){
                Step("redo",ctl.Redo);
                for(int n=0;n<3;n++)Step("undo",ctl.Undo);
                Need(d.Snapshot(d.View.Key).AsSpan().SequenceEqual(origin)&&d.View.RedoCount==3,track+" rewind");
            }else if(phase==3){
                for(int n=0;n<3;n++)Step("redo",ctl.Redo);
                for(int n=0;n<3;n++)Step("undo",ctl.Undo);
                Step("fork",()=>{ctl.Select(1);ctl.Move(0,1);});
                Block("staleRedo",ctl.Redo,"HISTORY");
                Step("undo",ctl.Undo);
                Step("redo",ctl.Redo);
            }else{
                Need(d.View.UndoCount==1&&d.View.RedoCount==0,track+" branch");
                Step("undo",ctl.Undo);
                Need(d.Snapshot(d.View.Key).AsSpan().SequenceEqual(origin),track+" final");
            }
        }
        Need(!store.HasUnsaved,"clean");
        LabFiles.Write(Log(phase),new{verdict="PASS",production="LOCKED",formalCells=0,merge=false,phaseB=false,
            phase,pid=Environment.ProcessId,start=Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks,
            previous,states,refused,guardChecks});
    }
}
