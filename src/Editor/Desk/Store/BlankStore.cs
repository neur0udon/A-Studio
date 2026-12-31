namespace AStudio;

internal sealed partial class DeskStore
{
    internal sealed record BlankRequest(string Layout,string Name);

    // A name labels a sheet, it is never part of a filename or a song ID.
    // Each confirmation starts an independent archive, even for equal names.
    internal Document StartBlank(BlankRequest request,Action<string,Document>? prepare=null){
        ArgumentNullException.ThrowIfNull(request);
        CheckFormat(request.Layout);
        if(!GoodName(request.Name))throw new ArgumentException("名称需为 1 至 60 个可显示字符，首尾不留空。");
        lock(gate){
            ForLibrary();VerifyBytes(lease,header);
            byte[] bytes=BlankSeed.Create(request.Layout,Guid.NewGuid());
            var plan=DeskSeeds.ExamineOrigin(bytes);
            if(!DeskSeeds.IsCopy(plan.Id)||plan.Layout!=request.Layout||plan.Objects!=0||
               plan.ShortRows!=0||plan.AppendBlock!=null||plan.Editable!=0||
               opened.ContainsKey(plan.Id)||Path.Exists(Path.Combine(root,"track-"+plan.Id))||
               Path.Exists(Path.Combine(root,"opened-"+plan.Id+".json")))
                throw Conflict("无法分配独立的空白起点");
            DeskSeeds.Install(plan,bytes);
            // The router is staged against the exact Document before the
            // first file, and the window activates it only after the receipt.
            return OpenCore(plan.Id,plan,prepareBlank:doc=>{
                var f=doc.View;
                if(f.Key.Hash!=plan.Hash||!f.Items.IsEmpty||f.Key.Revision!=0||
                   f.Layout!=plan.Layout||f.Ledger.Track!=plan.Id||f.Dirty)
                    throw Conflict("新建时起始谱面发生变化");
                prepare?.Invoke(plan.Id,doc);
                if(!ReferenceEquals(f,doc.View))throw Conflict("空白稿在登记前被更改");
            });
        }
    }
}
