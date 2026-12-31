using Avalonia;

namespace AStudio;

// The clipboard stays in this editor and is tied to the exact document
// revision. A cut is a deferred move. No row or segment is removed on Ctrl+X.
internal sealed partial class DesktopWindow {
    sealed record BatchRow81(int Index,Shape Key,RowStyleR7 Style){
        internal double Left=>Key.X+Style.Units/1_000_000d;
    }
    sealed record BatchHits81(InkPath Owner,long[] Times);
    sealed record BatchItems81(RevisionKey Frame,int Serial,bool Copy,BatchRow81[] Rows,
        InkPath[] Items,InkPath[] Remains,BatchHits81[] Loose,long First,long Last,double Low,double High,bool Sky);
    sealed record BatchGhost81(BatchItems81 Source,long Dt,int Dx,InkPath[] Moved,BatchHits81[] Hits);
    BatchItems81? batchArmed81;
    BatchGhost81? batchGhost81;

    static bool Floating81(InkPath v)=>v.Pen=="line"||v.Pen=="crush"&&v.Nodes.Any(n=>n.CenterX!=null);
    BatchItems81 GatherBatch81(bool copy,bool mirror=false){
        if(road.RangeTickR7!=null)throw new InvalidOperationException("请先选定结束拍。");
        if(BlockDeleteR7)throw new InvalidOperationException("请先显示 AIR 层。");
        if(book.Error!=null)throw new IOException(book.Error);
        var frame=session.Doc.View;
        var rows=StageRouter.Control.Selection.Order().Select(index=>{
            var key=frame.Items[index].Reference?.Short??throw new InvalidOperationException("选区含只读音符，请先取消选中这些音符。");
            return new BatchRow81(index,key,book.LanesR6.GetValueOrDefault(index));
        }).ToArray();
        var loose=new List<BatchHits81>();
        var items=new List<InkPath>();
        var remains=new List<InkPath>();
        var hits=road.ActionsR7.ToHashSet();
        if(road.MarkedAction is {} alone)hits.Add(alone);
        var byOwner=hits.ToLookup(h=>h.Id,h=>h.Tick);
        var affected=hits.Select(h=>h.Id).Concat(road.Marked).ToHashSet();
        foreach(var v in book.Current){
            if(!affected.Remove(v.Id))continue;
            if(v.Sky&&!road.Air)throw new InvalidOperationException("请先显示 AIR 层。");
            if(!road.Marked.Contains(v.Id)||road.MarkedAction?.Id==v.Id){
                var times=byOwner[v.Id].Order().ToArray();
                if(v.Actions==null||times.Length==0||times.Any(t=>Array.BinarySearch(v.Actions,t)<0))
                    throw new InvalidOperationException("选中的 Action 已变化，请重新选择。");
                loose.Add(new(v,times));
                continue;
            }
            // Actions travel once with their owning segment. At a shared
            // boundary an Action belonging to an untouched neighbour stays put.
            var picks=road.Parts.Picks(v.Id);
            if(picks.Length==0||picks.Length==v.Nodes.Length-1){
                items.Add(copy?v with{Id=Guid.NewGuid()}:v);
                continue;
            }
            bool reuse=!copy;
            foreach(var (run,slice) in CutR5.Pieces(v,picks)){
                var part=mirror?MirrorPiece813(v,run,slice):slice;
                if(!run.Selected){
                    if(!copy)remains.Add(part with{Id=Guid.NewGuid()});
                    continue;
                }
                items.Add(reuse?part:part with{Id=Guid.NewGuid()});
                reuse=false;
            }
        }
        if(affected.Count!=0)throw new InvalidOperationException("选区已变化，请重新选择。");
        if(rows.Length+items.Count+loose.Count==0)throw new InvalidOperationException("先选中音符或用 Shift + 左击标记两拍。");
        long first=DeskMotion.Limit,last=0;
        double low=-double.MaxValue,high=double.MaxValue;
        foreach(var row in rows){
            first=Math.Min(first,row.Key.Tick);last=Math.Max(last,row.Key.Tick);
            low=Math.Max(low,Math.Min(0,road.GridLeft108-row.Left));
            high=Math.Min(high,Math.Max(0,road.GridRight108-row.Key.Width-row.Left));
        }
        foreach(var v in items){
            first=Math.Min(first,v.First);last=Math.Max(last,v.Last);
            var (min,max)=CutR5.Limits(v,Floating81(v),road.XAxis108?.Min??0,road.XAxis108?.Max??16);
            low=Math.Max(low,min);high=Math.Min(high,max);
        }
        foreach(var h in loose){
            first=Math.Min(first,h.Times[0]);last=Math.Max(last,h.Times[^1]);
            // A separately selected Action is bound to its original rail.
            low=high=0;
        }
        if(copy&&rows.Length>0)StageRouter.Control.Execute(frame.Key,new(EditKind.Copy));
        return new(frame.Key,book.Serial,copy,rows,[..items],[..remains],[..loose],first,last,low,high,
            loose.Count!=0||items.Any(v=>v.Sky)||rows.Any(r=>r.Key.Kind==Variant.AirUC));
    }

    BatchHits81 ShiftHits81(BatchHits81 source,long dt,bool copy){
        var v=source.Owner;
        var selected=source.Times.ToHashSet();
        var shifted=source.Times.Select(t=>t+dt).ToArray();
        var all=v.Actions!.Where(t=>copy||!selected.Contains(t)).Concat(shifted).Order().ToArray();
        if(shifted[0]<=v.First||shifted[^1]>v.Last||all.Distinct().Count()!=all.Length)
            throw new InvalidOperationException("独立选中的 Action 必须落在原线上未占用的拍点。");
        var next=v.WithHits81(all);
        if(v.ActionWidths81!=null){
            var widths=all.Select(t=>selected.Contains(t-dt)?v.ExactActionWidth(t-dt):v.ExactActionWidth(t)).ToArray();
            next=next with{ActionWidths81=widths};
        }
        next.Validate();
        for(int i=0;i<shifted.Length;i++)
            if((road.Grid91.Moved(copy?null:v.ActionPoint(source.Times[i]),next.ActionPoint(shifted[i]),v.Pen=="line")??Center813.ActionChange(v,source.Times[i],next,shifted[i])) is {} issue)
                throw new InvalidOperationException(issue);
        return new(next,shifted);
    }
    BatchGhost81 PlanBatch81(BatchItems81 group,long dt,int dx){
        if(group.Frame!=session.Doc.View.Key||group.Serial!=book.Serial||group.Sky&&!road.Air||
            !StageRouter.Control.Selection.Order().SequenceEqual(group.Rows.Select(r=>r.Index)))
            throw new InvalidOperationException("选区或谱面已变化，请重新选择。");
        if(dt< -group.First||dt>DeskMotion.Limit-group.Last||dx<group.Low||dx>group.High)
            throw new InvalidOperationException("整组选区超出谱面范围。");
        foreach(var row in group.Rows){
            if((dx!=0||group.Copy)&&road.Grid91.X(row.Left+dx+row.Key.Width*.5,row.Key.Width) is {} reason)
                throw new InvalidOperationException(reason);
        }
        var moved=group.Items.Select(v=>CutR5.Shift(v,dx,dt,Floating81(v))).ToArray();
        for(int i=0;i<moved.Length;i++)
            if((road.Grid91.Change(group.Copy?null:group.Items[i],moved[i])??Center813.PathChange(group.Items[i],moved[i])) is {} issue)
                throw new InvalidOperationException(issue);
        var hits=group.Loose.Select(h=>ShiftHits81(h,dt,group.Copy)).ToArray();
        return new(group,dt,dx,moved,hits);
    }

    void PublishBatch81(BatchGhost81 plan){
        var g=plan.Source;
        if(g.Frame!=session.Doc.View.Key||g.Serial!=book.Serial||!CanEditRoad)throw new InvalidOperationException("谱面已变化，请重新选择。");
        if(plan.Dt==0&&plan.Dx==0&&!g.Copy)return;
        InkPath[] put=[..plan.Moved,..g.Remains,..plan.Hits.Select(h=>h.Owner)];
        int[] selected=g.Rows.Select(r=>r.Index).ToArray();
        if(g.Rows.Length==0){
            SavePaths81("edit",put,[],false);
        }else{
            int start=session.Doc.View.Items.Length;
            // Keep the native group intact and put only its remaining signed
            // displacement into the project. This includes drags where the
            // real keys have crossed an edge but their anchors can no longer move.
            int native=Math.Clamp(plan.Dx,-g.Rows.Min(r=>r.Key.X),16-g.Rows.Max(r=>r.Key.X+r.Key.Width));
            int extra=plan.Dx-native;
            var request=g.Copy?new Request(EditKind.Paste,g.Rows.Min(r=>r.Key.Tick)+plan.Dt,
                g.Rows.Min(r=>r.Key.X)+native){AlignOrigin=true}:new Request(EditKind.Move,plan.Dt,native);
            var props=new List<PathBook.OffsetR6>();
            if(g.Copy||extra!=0)for(int i=0;i<g.Rows.Length;i++){
                var style=g.Rows[i].Style;
                if(extra!=0&&style.Units%1_000_000!=0)throw new InvalidOperationException("请先对齐旧谱的半格偏移。");
                int value=checked(style.Units+extra*1_000_000);
                if(!g.Copy||value!=0||style.Lean!=0||style.Inverted)
                    props.Add(new(g.Copy?start+i:g.Rows[i].Index,value){Lean=style.Lean,Inverted=style.Inverted});
            }
            var offsets=props.Count==0?null:props.ToArray();
            if(!g.Copy&&native==0&&plan.Dt==0)SavePaths81("edit",put,[],false,offsets);
            else CommitBatchRows813(g,request,g.Copy?"batch-paste":"batch-move",put,offsets,selected);
            if(g.Copy)selected=Enumerable.Range(start,g.Rows.Length).ToArray();
        }
        SelectBatch813(selected,plan.Moved,plan.Hits);
        RoadReport($"已{(g.Copy?"复制":"移动")}到 {g.First+plan.Dt} t · {PlayHint("history.undo")} 撤销");
    }
    // Keep native row mutations and their path/style attachment on a single
    // undo step, including when the native checkpoint needs to be retried.
    void CommitBatchRows813(BatchItems81 g,Request request,string action,InkPath[] put,PathBook.OffsetR6[]? offsets,int[] selected){
        var control=StageRouter.Control;
        var check=control.Can(g.Frame,request);
        if(!check.Enabled)throw new InvalidOperationException(check.Reason);
        if(put.Length==0&&offsets==null)StageCommit(request,g.Frame);
        else{
            book.RequireCurrent();
            if(session.HasUnsaved||checkpoint.StorageFault)checkpoint.Flush();
            int serial=book.Serial;
            control.Execute(g.Frame,request);
            book.Native(session.Doc.LastEntryR6);
            try{
                book.Publish(session,action,put,[],offsets,checkpoint.Flush);
            }catch{
                if(book.Serial==serial){
                    control.Execute(session.Doc.View.Key,new(EditKind.Undo));
                    book.Native(session.Doc.LastEntryR6);
                    control.SelectAt(session.Doc.View.Key,false,selected);
                }
                throw;
            }finally{
                if(book.Serial!=serial){road.ClearMarksR5();EndPath();}
                ResetPile();flatData=null;ClearMark();RebuildRoad();
            }
        }
    }
    void SelectBatch813(int[] selected,InkPath[] paths,BatchHits81[] hits){
        StagedSelection(selected);
        foreach(var v in paths){
            road.Marked.Add(v.Id);
            for(int i=0;i<v.Nodes.Length-1;i++)road.Parts.Toggle(v.Id,i);
        }
        foreach(var h in hits)foreach(long tick in h.Times)road.ActionsR7.Add((h.Owner.Id,tick));
        road.BatchR7=true;
        RefreshRoadTools();road.InvalidateVisual();
    }
}
