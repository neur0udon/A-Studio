namespace AStudio;

// A crash can leave a complete r0 without the final opened-* receipt. Empty
// origins are deliberately ineligible for the ordinary single-file importer.
// Repair can publish that one receipt only, using the same checks as import.
internal sealed partial class DeskStore
{
    internal sealed record BlankRegistration(DeskSeeds.SourcePlan Plan,string First);

    // Both the library and a history-bearing transfer use this predicate.
    // Never attach even a byte-perfect seed to a disputed first registration.
    void RequireBlankFirst(string id){
        var index=ScanIndex();
        if(index.Warning!=""||index.Latest.ContainsKey(id))
            throw Conflict("检测到先前的名称或位置记录，无法确认为起稿中断");
    }
    internal BlankRegistration CheckBlankRegistration(string id){
        CheckFormat(id);
        lock(gate){
            ForLibrary();
            if(!DeskSeeds.IsCopy(id)||opened.ContainsKey(id))
                throw Conflict("不能补全正在使用的稿件");
            string folder=Path.Combine(root,"track-"+id);
            string ticket=Path.Combine(root,"opened-"+id+".json");
            LabFiles.GuardFile(ticket);
            if(Path.Exists(ticket)||!Directory.Exists(folder))
                throw Conflict("仅能补全没有登记文件的完整空白首代");
            RequireBlankFirst(id);
            LabFiles.GuardFolder(folder);
            var source=PinnedRead(folder,"origin.mgxc",raw=>{
                if(!BlankSeed.TryRead(raw,out var fmt,out _))
                    throw Conflict("非空白起点请用「起稿」重新预检原副本");
                var plan=DeskSeeds.ExamineOrigin(raw);
                if(plan.Id!=id||plan.Objects!=0||plan.Layout!=fmt)
                    throw Conflict("空白起点与所选编号不一致");
                return plan;
            },1024);
            var state=InspectSlot(source);
            if(state.Exists||state.First==null)throw Conflict("首代与登记状态不符");
            return new(source,state.First);
        }
    }
    internal void CompleteBlankRegistration(BlankRegistration preview){
        ArgumentNullException.ThrowIfNull(preview);
        lock(gate){
            if(preview!=CheckBlankRegistration(preview.Plan.Id))
                throw Conflict("核对后首代发生变化，请刷新列表");
            _=OpenCore(preview.Plan.Id,preview.Plan,preview.First);
        }
    }
}
