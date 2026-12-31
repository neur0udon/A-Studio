namespace AStudio;

// A03 local reference files only. A text match is never evidence of a native
// text write by Margrete. Run after LabFiles.Validate in a fresh experiment.
internal static class DeskTextProof
{
    const string Manifest="d8f55f80ebd47d090fc4ced929985ae48c331fe8ee4fa82f1d841fc6fbf51fcd";
    const string LocalCsv="97063615bed89b950c98717f35f2fc27de3270fa2e6266dd3b017d60812f763b";
    const long Tick=14400;
    const int Row=39,Width=4;
    // Deduplicated from the pinned 180 rows of results/local.csv. The original
    // sequence (including cursor depth) is reconstructed separately below.
    static readonly Dictionary<string,string> Gold=new(StringComparer.Ordinal){
        ["T-E"]="0acab0d42a0be6fb7cc3207a2d0026936371903c40ea42c1af447a8f94c76610",
        ["T-eU@2"]="637e37fb8d6783a40428c377d76c2f5cf3ef8a977300d39e83bef20d1fd416b9",
        ["T-eU@8"]="d4eb5392ebb86cbae9e15b651ba1c153042bda3e2b0ec29bc225bfee8b2c93d0",
        ["T-fA@2"]="e3d1cde6d85b06f1e44639f58fc2e4ed15b6421c5eebabcb8be1f121c9163337",
        ["T-fA@8"]="4e401038246134f0b6114bc0e205d88e417ea860ae5f23e3136c9445106eb897",
        ["T-dN@2"]="95b51a651ac0d3783370318dfebd61ae6ecd8e9764140b4fa6bdf858a1bb787a",
        ["T-dN@8"]="12fa9aadd47e317f0b77510191e4599ebd70e3764e6d4202b3e801fb5842f923",
        ["T-fL@2"]="0e9aa3e2b3d28c9f77addb836714fee5409e079cb10feea1a8cf922a6afef4a6",
        ["T-fL@8"]="f3d90a6415dd49bde0e8d2392322aa2f659f8ca635149c31b7a2eab01349c88e",
        ["T-fR@2"]="3270032bc43b1da1eebb87a37a75a8de5ec24482944591fbd6e1bb9c85af2b2a",
        ["T-fR@8"]="7f6a11e3a080f7774b4e84f18a992a92b63d8eca3c11f1e4a86f59f14881a0be",
        ["G-E"]="9ba97b02b67d487d1c70a142b7a904c9f88409ac0dd3ac8015a0a26907cd13c2",
        ["G-eU@2"]="302f45697037c7d5cb5f71c68b385fcb1c761a158da38df57d6998f4c38fc307",
        ["G-eU@8"]="40fbed084f5c2b825a207e6af6e6785fcccde89ccdca918a21be1300d7024d52",
        ["G-fA@2"]="4ab7eb1769a111e3ca65707c9f7e1a8f0ac65cbbdf109ae4ffa737a132d8121c",
        ["G-fA@8"]="f54d046400283a52be8342be45fa5f0418de37e177a39d039bb0b0ca50cadb46",
        ["G-dN@2"]="f6f5543585f6ecad3a37fd9230993cf148240528b5f8c0fc1fe4366afb93a327",
        ["G-dN@8"]="bd85a35e3684368a7fab7dd8d0adb2c4865cd3898c094884e2cff806ba3df415",
        ["G-fL@2"]="789137d18c1156565a4dfad561c58b64f7a8c39ad5805cc8538a3f7b68860bd6",
        ["G-fL@8"]="4c3bcbc623ab731e9ddc47a500476df04c27033af3b1cb5f5352425b352f6f38",
        ["G-fR@2"]="998adf7cfc050f1a65fd976b6e6a5a990ae9e1e4eadacf8ee0a679287de17639",
        ["G-fR@8"]="3440e2dce169f63f5e818fad783751cc6ff878cc205fe959bccb4cf854ec2236",
    };

    sealed record Stage(string State,string Operation,Shape? Note);
    static Stage[] Route(string tag){
        var kind=tag switch{
            "eU"=>Variant.ExUp,"dN"=>Variant.Damage,"fA"=>Variant.FlickAuto,
            "fL"=>Variant.FlickLeft,"fR"=>Variant.FlickRight,
            _=>throw new InvalidDataException("未登记的文本对照")
        };
        List<Stage> stages=[new("E","start",null)];
        if(tag is "fL" or "fR")
            stages.Add(new("fA@2","insert",new(Variant.FlickAuto,Tick,2,Width)));
        stages.Add(new(tag+"@2",stages.Count==1?"insert":"turn",new(kind,Tick,2,Width)));
        stages.Add(new(tag+"@8","moveX",new(kind,Tick,8,Width)));
        stages.Add(new("E","drop",null));
        return stages.ToArray();
    }
    static void Check(bool ok,string context){
        if(!ok)throw new InvalidDataException("文本回放校验未通过 · "+context);
    }
    static byte[] ReadVerified(string path){
        LabFiles.GuardFile(path);
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        LabFiles.CheckHandle(f);
        Check(f.Length is >0 and <=1048576,path);
        var data=new byte[checked((int)f.Length)];
        f.ReadExactly(data);
        return data;
    }
    static void CheckRows(Frame frame,Frame original,Shape? tail,string where){
        Check(frame.Layout==original.Layout&&original.Items.Length==Row&&
            frame.Items.Length==Row+(tail==null?0:1),where+" · layout");
        // A standalone export has no template lineage unless its bytes match
        // the original seed. It must not acquire the seed's overlay privileges.
        bool native=frame.Key.Document==original.Key.Document||frame.Key.Hash==original.Key.Hash;
        Check(original.NativeLayers&&frame.NativeLayers==native,where+" · layer provenance");
        for(int i=0;i<Row;i++){
            var a=frame.Items[i];var b=original.Items[i];
            if(!native&&(b.GroundTap||b.GroundChain)){
                Check(b.Reference==null&&a.Reference==null,where+" · protected row "+i);
                b=b with{GroundTap=false,GroundChain=false,Block="超出 A 批短键范围"};
            }
            Check((a with{Reference=null})==(b with{Reference=null})&&
                a.Reference?.Short==b.Reference?.Short,where+" · record "+i);
        }
        if(tail!=null)Check(frame.Items[Row].Reference?.Short==tail,where+" · target");
    }
    static void CheckReceipt(byte[] data,Frame frame,string name,int columns,Entry[] history){
        using var doc=JsonDocument.Parse(data,new(){AllowDuplicateProperties=false});
        var r=doc.RootElement;
        Check(r.GetProperty("schema").GetInt32()==1&&r.GetProperty("chart").GetString()==name&&
            r.GetProperty("layout").GetString()==frame.Layout&&r.GetProperty("detectedLayout").GetString()==frame.Layout&&
            r.GetProperty("format").GetString()=="MGCF0/V2"&&r.GetProperty("shortColumns").GetInt32()==columns&&
            r.GetProperty("shortRows").GetInt32()==frame.Items.Length-Row+3&&
            r.GetProperty("sourceSHA256").GetString()==Gold[frame.Layout+"-E"]&&
            r.GetProperty("sha256").GetString()==frame.Key.Hash&&r.GetProperty("document").GetGuid()==frame.Key.Document&&
            r.GetProperty("revision").GetInt32()==frame.Key.Revision&&r.GetProperty("undo").GetInt32()==frame.UndoCount&&
            r.GetProperty("redo").GetInt32()==frame.RedoCount&&r.GetProperty("dirty").GetBoolean()==frame.Dirty&&
            r.GetProperty("production").GetString()=="LOCKED"&&r.GetProperty("formalCells").GetInt32()==0,
            name+" · receipt");
        var saved=r.GetProperty("history").Deserialize<Entry[]>(LabFiles.Json);
        Check(saved!=null&&JsonSerializer.Serialize(saved,LabFiles.Json)==JsonSerializer.Serialize(history,LabFiles.Json),
            name+" · journal");
    }
    internal static void Test(string directory){
        LabFiles.GuardFolder(directory);
        var output=Path.Combine(directory,"text-proof.json");
        var root=Path.Combine(directory,"text-samples");
        Check(!Path.Exists(root)&&!Path.Exists(output),"输出目标须为空");
        Directory.CreateDirectory(root);LabFiles.GuardFolder(root);
        var rows=new List<object>();
        int cases=0,edits=0,undos=0,redos=0;
        foreach(var layout in new[]{"T","G"})
        foreach(var tag in new[]{"eU","fA","dN","fL","fR"}){
            int columns=layout=="T"?11:10;
            var key=$"{layout}-{tag}-path";
            var folder=Directory.CreateDirectory(Path.Combine(root,key)).FullName;
            LabFiles.GuardFolder(folder);
            var seed=LabFiles.Source(layout);
            var doc=new Document(seed);
            var original=doc.View;
            var ui=new Controller(doc);
            var stages=Route(tag);
            int step=0,last=0;
            Check(original.Layout==layout&&original.Key.Hash==Gold[layout+"-E"],key+" · seed");
            void Record(string action,int undo,int redo){
                var current=doc.View;
                var stage=stages[undo];
                var hash=Gold[layout+"-"+stage.State];
                var file=$"runs/main/cases/{key}/{step:D2}-{action}.mgxc";
                Check(current.Key.Document==original.Key.Document&&current.Key.Revision==step&&
                    current.UndoCount==undo&&current.RedoCount==redo&&current.Key.Hash==hash&&
                    current.Dirty==(hash!=original.Key.Hash)&&doc.Meter==(step,step)&&
                    ui.Selection.IsEmpty&&ui.Preview.IsEmpty,file+" · history");
                CheckRows(current,original,stage.Note,file);
                var history=doc.History();
                Check(history.Length==step,file+" · length");
                if(step>0){
                    var record=history[^1];
                    var old=stages[last];
                    Check(record.Mode==(action=="apply"?"edit":action)&&record.Revision==step&&
                        record.Before==Gold[layout+"-"+old.State]&&record.After==hash,file+" · link");
                    if(action=="apply"){
                        var delta=new Change(old.Note==null?-1:Row,old.Note,stage.Note);
                        Check(record.Changes.Length==1&&record.Changes[0]==delta,file+" · change");
                    }else Check(record.Changes.Length==0,file+" · traversal");
                }
                var path=DeskExports.Save(doc,folder);
                var receipt=Path.ChangeExtension(path,".journal.json");
                var raw=ReadVerified(path);
                Check(ReferenceEquals(current,doc.View)&&LabFiles.Digest(raw)==hash&&
                    raw.AsSpan().StartsWith("MGCF0\nVERSION\t2\n"u8),file+" · published");
                Check(raw.AsSpan().StartsWith(seed),file+" · original bytes");
                var reloaded=new Document(raw).View;
                Check(reloaded.Key.Document!=original.Key.Document&&reloaded.Key.Hash==hash&&
                    reloaded.Key.Revision==0&&reloaded.UndoCount==0&&reloaded.RedoCount==0&&!reloaded.Dirty,
                    file+" · independent reopen");
                CheckRows(reloaded,original,stage.Note,file+" · reread");
                var log=ReadVerified(receipt);
                CheckReceipt(log,current,Path.GetFileName(path),columns,history);
                rows.Add(new{
                    @case=key,layout,tag,columns,step,action,operation=action=="apply"?stage.Operation:action,
                    before=stages[last].State,after=stage.State,undo,redo,dirty=current.Dirty,sha256=hash,
                    size=raw.Length,records=reloaded.Items.Length,protectedRecords=Row,gold=file,
                    chart=Path.GetRelativePath(directory,path).Replace('\\','/'),
                    journal=Path.GetRelativePath(directory,receipt).Replace('\\','/'),
                    journalSHA256=LabFiles.Digest(log)
                });
                step++;last=undo;
            }
            Record("start",0,0);
            int depth=stages.Length-1;
            for(int i=1;i<=depth;i++){
                var stage=stages[i];
                if(stage.Operation=="insert")ui.Add(stage.Note!);
                else{
                    ui.Hit(Tick,stages[i-1].Note!.X);
                    Check(ui.Selection.Length==1&&ui.Selection[0]==Row,key+" · hit");
                    switch(stage.Operation){
                        case "turn":ui.Turn(stage.Note!.Kind);break;
                        case "moveX":ui.Move(0,6);break;
                        case "drop":ui.Delete();break;
                        default:throw new InvalidDataException(key);
                    }
                }
                edits++;Record("apply",i,0);
                ui.Undo();undos++;Record("undo",i-1,1);
                ui.Redo();redos++;Record("redo",i,0);
            }
            for(int i=depth-1;i>=0;i--){ui.Undo();undos++;Record("undo",i,depth-i);}
            for(int i=1;i<=depth;i++){ui.Redo();redos++;Record("redo",i,depth-i);}
            Check(step==1+5*depth&&doc.View.Key.Hash==original.Key.Hash,key+" · cycle");
            cases++;
        }
        Check((cases,rows.Count,edits,undos,redos)==(10,180,34,68,68),"汇总");
        LabFiles.Write(output,new{
            verdict="PASS",production="LOCKED",formalCells=0,denominator=18,mergeIntoM24=false,phaseB=false,
            format="MGCF0/V2",nativeTextSaveProven=false,scope="LOCAL_ONLY",reference="a-matrix-03",
            manifestSHA256=Manifest,localCsvSHA256=LocalCsv,cases,frames=rows.Count,revisions=edits+undos+redos,
            edits,undos,redos,uniqueHashes=Gold.Count,rows
        });
    }
}
