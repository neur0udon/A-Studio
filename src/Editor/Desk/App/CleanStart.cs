namespace AStudio;

internal sealed partial class DesktopWindow
{
    // Create r0 on the recipient's computer. Never ship or reuse a prebuilt
    // document ID, undo list, preference file, audio binding or viewport.
    DeskSession StartCleanSession(){
        var catalog=store.Catalog();
        foreach(var sheet in catalog){
            if(sheet.Binding==null)continue;
            DeskStore.Position? last;
            try{
                last=store.Resume(sheet);
            }catch(Exception error)when(error is IOException or InvalidDataException or
                                         UnauthorizedAccessException or ChartEditException or
                                         System.Text.Json.JsonException){
                DeskProgram.Log("resume",error);
                continue;
            }
            var active=new DeskSession(store,prefs,sheet.Id);
            if(last!=null){active.Origin=last.Origin;active.Range=last.Range;}
            savedName=sheet.Name;
            if(sheet.Id!=catalog[0].Id)
                curveNoticeR7="最近的稿件未能恢复，已打开其他存档。可在「打开谱面」中核对。";
            return active;
        }
        // An interrupted first registration remains available for repair in the library.
        if(catalog.Length>0)curveNoticeR7="旧稿未能恢复，已保留原文件。可在「打开谱面」中核对。";
        const string name="未命名";
        var doc=store.StartBlank(new("B",name));
        var session=new DeskSession(store,prefs,doc.View.Ledger.Track);
        savedName=name;
        RememberView(new(session.Track,session.Origin,session.Range),true,name);
        return session;
    }
}
