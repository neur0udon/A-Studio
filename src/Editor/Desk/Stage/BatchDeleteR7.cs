namespace AStudio;

internal sealed partial class DesktopWindow {
    // Make a complete plan before touching either the native document or its
    // companion paths. In particular, a locked row must veto the entire edit.
    bool DeleteBatchR7(){
        var data=road.Data!;
        var rows=StageRouter.Control.Selection;
        if(!road.BatchR7||road.Marked.Count==0&&road.ActionsR7.Count==0)return false;
        if(rows.Any(i=>data.Frame.Items[i].Reference==null)){
            RoadReport("选区包含只读记录，已保留整个选区。",true);return true;
        }
        var affected=road.Marked.Concat(road.ActionsR7.Select(a=>a.Id)).ToHashSet();
        var put=new List<InkPath>();
        var remove=new List<Guid>();
        var hits=road.ActionsR7.ToLookup(a=>a.Id,a=>a.Tick);
        foreach(var source in book.Current){
            if(!affected.Remove(source.Id))continue;
            if(source.Sky&&!road.Air){RoadReport("请先显示 AIR 层。",true);return true;}
            var v=source;
            if(hits.Contains(v.Id)){
                var deleted=hits[v.Id].ToHashSet();
                if(v.Actions==null||!deleted.IsSubsetOf(v.Actions))throw new InvalidOperationException("选中的 Action 已变化，请重选。");
                v=v.WithHits81(v.Actions.Where(t=>!deleted.Contains(t)).ToArray());
            }
            if(!road.Marked.Contains(v.Id)){put.Add(v);continue;}
            var picks=road.Parts.Picks(v.Id);
            if(picks.Length==0){remove.Add(v.Id);continue;}
            bool kept=false;
            foreach(var (run,part) in CutR5.Pieces(v,picks)){
                if(run.Selected)continue;
                put.Add(kept?part with{Id=Guid.NewGuid()}:part);
                kept=true;
            }
            if(!kept)remove.Add(v.Id);
        }
        if(affected.Count!=0)throw new InvalidOperationException("选中内容已变化，请重选。");
        int count=BatchCountR7();
        if(rows.Length==0)PathSave("edit",[..put],[..remove]);
        else DeleteMixedR7(data.Frame.Key,[..rows],[..put],[..remove]);
        RoadReport($"已删除 {count} 项 · {PlayHint("history.undo")} 撤销");
        return true;
    }

    void DeleteMixedR7(RevisionKey key,int[] rows,InkPath[] put,Guid[] remove){
        var control=StageRouter.Control;
        if(!CanEditRoad||key!=session.Doc.View.Key)throw new InvalidOperationException("画面已变更，请重新点选。");
        book.RequireCurrent();
        if(session.HasUnsaved||checkpoint.StorageFault)checkpoint.Flush();
        int serial=book.Serial;
        control.Execute(key,new(EditKind.Delete));
        book.Native(session.Doc.LastEntryR6);
        try{
            // Match the prepared-offset protocol. The line packet is secured
            // first and belongs to the very same undo step as the native rows.
            book.Publish(session,"combined",put,remove,saveAnchor:checkpoint.Flush);
        }catch{
            if(book.Serial==serial){
                control.Execute(session.Doc.View.Key,new(EditKind.Undo));
                book.Native(session.Doc.LastEntryR6);
                control.SelectAt(session.Doc.View.Key,false,rows);
            }
            throw;
        }finally{
            if(book.Serial!=serial){road.ClearMarksR5();EndPath();}
            ResetPile();flatData=null;ClearMark();RebuildRoad();
        }
    }
}
