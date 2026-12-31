namespace AStudio;

internal sealed partial class DeskPrefs
{
    internal static void Test(string directory){
        _=new DeskPrefs(directory);
        var root=Path.Combine(directory,"settings-probe");
        if(Path.Exists(root))throw new IOException("设置测试需要独立的新目录");
        Directory.CreateDirectory(root);
        var doc=new Document(LabFiles.Source("B"));
        var original=doc.View;
        var checks=new List<string>();
        void Require(bool ok,string label){
            if(!ok||doc.View!=original||doc.History().Length!=0)throw new InvalidDataException("桌面设置检查失败 "+label);
            checks.Add(label);
        }
        void Reject(string code,Action op,string label){
            try{op();}
            catch(ChartEditException ex)when(ex.Code==code){Require(true,label);return;}
            catch(InvalidDataException)when(code=="FORMAT"){Require(true,label);return;}
            catch(IOException)when(code=="PATH"){Require(true,label);return;}
            throw new InvalidDataException("预期拒绝 "+label);
        }

        var p=new DeskPrefs(root);
        var a=p.Create(doc);
        var originalMirror=new Chord("M",Ctrl:true);
        var mirror=new Chord("M",Ctrl:true,Shift:true);
        Require(a.Keys["selection.mirror"]==originalMirror&&BindingDraft.Default("selection.mirror")==originalMirror,"desktop mirror default");
        var undo=new Chord("Z",Ctrl:true);
        Require(p.Width==4&&p.Divisions==4&&p.Generation==0&&!p.ReadOnly&&!Directory.EnumerateFileSystemEntries(root).Any(),
            "first launch does not write");
        Reject("PATH",()=>new DeskPrefs(Path.Combine(root,"..","settings-probe")),"directory alias");
        Reject("BOUNDS",()=>p.Save(a,20,4),"width range");
        Reject("FORMAT",()=>p.Save(a,5,GridDensity.EveryTick+1),"division range");
        Reject("N_CREATE",()=>p.Save(a,5,4,Variant.Flick),"N creation");
        Reject("FLICK_STEPS",()=>p.Save(a,4,4,Variant.FlickLeft),"L needs A");
        Reject("FLICK_STEPS",()=>p.Save(a,4,4,Variant.FlickRight),"R needs A");
        foreach(var chord in Host){
            Reject("HOST_KEY",()=>p.Rebind(a,"selection.mirror",chord,true),"reserved "+chord);
        }
        foreach(var key in new[]{"F1","F2","F3"})
            Require(!Host.Contains(new Chord(key)),"no layout shortcut "+key);
        Reject("CONFLICT",()=>p.Rebind(a,"selection.mirror",undo),"conflict");
        Reject("RESERVED",()=>p.Rebind(a,"selection.mirror",new Chord("Escape")),"Escape");
        Require(p.Generation==0&&a.Keys["selection.mirror"]==originalMirror&&a.Keys["history.undo"]==undo,
            "failed draft leaves live router unchanged");

        p.Save(a,6,3,Variant.FlickAuto);
        p.Rebind(a,"selection.mirror",mirror);
        p.Save(a,6,3);
        Require(p.Generation==2&&p.Brush==Variant.FlickAuto&&p.Width==6&&p.Divisions==3,
            "same settings do not allocate extra generation");
        var other=new DeskPrefs(root);
        var b=other.Create(doc);
        Require(other.Width==6&&other.Divisions==3&&other.Brush==Variant.FlickAuto&&
            b.Keys["selection.mirror"]==mirror&&other.Notice.Length==0,"reopen");
        Require(b.Button(original.Key,"tools.place"),"activate brush");
        var point=new ChartPoint(33333,2);
        var held=b.Begin(original.Key,point);
        Require(b.Control.Preview.Single().After==new Shape(Variant.FlickAuto,doc.Snap(point.Tick,3),2,6),
            "configured brush and snapping");
        Reject("PREVIEW",()=>other.Rebind(b,"selection.mirror",null),"do not drop an active preview");
        Require(other.Generation==2&&b.Captured,"preview preserved");
        b.LoseCapture(held);

        p.Rebind(a,"selection.mirror",undo,true);
        Require(a.Keys["selection.mirror"]==undo&&a.Keys["history.undo"]==null,"replace old binding");
        Reject("EXTERNAL",()=>other.Reset(b,"selection.mirror"),"stale writer rejected");
        Require(other.Generation==2&&b.Keys["selection.mirror"]==mirror,"stale writer keeps old binding");
        var next=other.Create(new Document(LabFiles.Source("T")));
        Reject("STALE",()=>other.Save(b,5,4),"late settings callback");
        Require(next.Keys["history.undo"]==null&&next.Keys["selection.mirror"]==undo,"clear survives difficulty change");
        Reject("CONFLICT",()=>other.Reset(next,"history.undo"),"reset needs explicit replacement");
        other.Reset(next,"history.undo",true);
        Require(next.Keys["history.undo"]==undo&&next.Keys["selection.mirror"]==null,"reset explicitly replaces");
        other.Rebind(next,"selection.mirror",mirror);
        other.ResetAll(next);
        Require(next.Keys["selection.mirror"]==originalMirror&&other.Width==6&&other.Divisions==3,"reset does not alter brush");
        var pending=new BindingDraft(other,next);
        var stale=new BindingDraft(other,next);
        int prior=other.Generation;
        var redo=new Chord("Y",Ctrl:true);
        Require(pending.Conflict("history.redo",undo)=="history.undo","draft detects competing action");
        Reject("HOST_KEY",()=>pending.Assign("history.undo",new Chord("F8")),"no reserved shortcut in draft");
        Reject("CONFLICT",()=>pending.Assign("history.redo",undo),"no implicit replacement");
        pending.Assign("history.redo",undo,true);
        pending.Assign("history.undo",redo);
        Require(pending.Changes==2&&other.Generation==prior&&next.Keys["history.undo"]==undo,
            "swap draft has no side effects");
        pending.Apply();
        Require(other.Generation==prior+1&&next.Keys["history.undo"]==redo&&next.Keys["history.redo"]==undo,
            "apply all changes in one generation");
        stale.Assign("selection.mirror",mirror);
        Reject("STALE",stale.Apply,"late dialog submission");
        var reset=new BindingDraft(other,next);
        reset.Defaults();
        Require(reset.Changes==2&&reset.Keys["selection.mirror"]==originalMirror&&next.Keys["history.undo"]==redo,"default reset awaits apply");
        reset.Apply();
        Require(next.Keys["history.undo"]==undo&&next.Keys["history.redo"]==redo&&other.Brush==Variant.FlickAuto,
            "dialog preserves placement brush");
        int good=other.Generation;
        using(var busy=new FileStream(other.At(good),FileMode.Open,FileAccess.Read,FileShare.None)){
            LabFiles.CheckHandle(busy);
            var fallback=new DeskPrefs(root);
            var safe=fallback.Create(doc);
            Require(fallback.ReadOnly&&fallback.Notice.Length>0&&fallback.Generation==good-1,"locked head fallback");
            Reject("LOCKED",()=>fallback.Save(safe,2,2),"locked head no write");
        }

        // Corrupt and future-version files are created solely as new fault fixtures.
        LabFiles.Write(other.At(good+1),new {invalid=true});
        var recovery=new DeskPrefs(root);
        var restored=recovery.Create(new Document(LabFiles.Source("G")));
        Require(recovery.Generation==good&&recovery.Notice.Length>0&&!recovery.ReadOnly,"invalid head fallback");
        recovery.Save(restored,7,8);
        Require(recovery.Generation==good+2&&recovery.Notice.Length==0&&File.Exists(other.At(good+1)),
            "save after fallback keeps the bad generation");
        LabFiles.Write(other.At(good+3),new {Profile=new {Version=2}});
        var future=new DeskPrefs(root);
        var last=future.Create(doc);
        Require(future.ReadOnly&&future.Generation==good+2&&future.Width==7&&future.Divisions==8,"future version read only");
        Reject("LOCKED",()=>future.Save(last,4,4),"future version no overwrite");
        Require(!File.Exists(other.At(good+4))&&doc.View==original,"no chart writes");
        LabFiles.Write(Path.Combine(root,"result.json"),new{verdict="PASS",assertions=checks.Count,checks,
            generations=good+3,recovered=future.Generation,production="LOCKED",formalCells=0});
    }
}
