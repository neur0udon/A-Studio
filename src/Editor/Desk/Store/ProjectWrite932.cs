using Microsoft.Win32.SafeHandles;
using System.Text;
using System.Threading;
namespace AStudio;

internal static partial class DeskExports
{
    // Take all live pointers out of the worker. Only the snapshot and the
    // immutable cached song are used while the next edits are being made.
    internal sealed record FileSnapshot932(string Name,byte[] Chart,byte[] Journal,byte[]? Origin,
        byte[]? Layer,string Title,ProjectSound813.State Sound);

    internal static FileSnapshot932 Snapshot932(DeskSession session,PathBook book,string title,ProjectSound813.State sound){
        var doc=session.Doc;
        var frame=doc.View;
        var key=frame.Key;
        var track=session.Track;
        Require(frame.Ledger.CanExport(frame.Dirty),"编辑历史已超出单文件容量。");
        var layer=book.Export(session);
        var bytes=doc.Snapshot(key);
        var origin=DeskSeeds.IsCopy(track)?DeskSeeds.Open(track):null;
        string name=$"desk-{track}-r{key.Revision:D6}-{Guid.NewGuid():N}.mgxc";
        var receipt=ProjectReceipt(name,frame,doc.SourceHash,bytes.Length,key.Document,frame.Dirty,doc.History());
        var journal=Encode(receipt);
        Require(journal.Length==frame.Ledger.ExportBytes(frame.Dirty)&&journal.Length<=Limit&&
            ReferenceEquals(frame,doc.View),"保存时修订发生变化，请重新保存。");
        return new(name,bytes,journal,origin,layer,title,sound);
    }
}

internal static partial class ProjectPack813
{
    // Exactly the same manifest, ZIP writer and read-back checks as F8.
    // No unpacked chart or history sidecars are written beside the target.
    internal static Contents WriteSnapshot932(FileStream output,DeskExports.FileSnapshot932 copy){
        var sound=copy.Sound;
        var music=Metadata(copy.Title,sound.OffsetMs,sound.Song);
        var inputs=new List<(Part,Stream)>();
        Part Add(string name,byte[] bytes,int limit){
            Check(bytes.Length>0&&bytes.Length<=limit,"工程内容为空或超过容量上限。");
            var part=new Part(name,bytes.Length,LabFiles.Digest(bytes));
            inputs.Add((part,new MemoryStream(bytes,false)));
            return part;
        }
        string name=copy.Name;
        _=Revision(name);
        var chart=Add(name,copy.Chart,LedgerSize.Limit);
        var journal=Add(Path.ChangeExtension(name,".journal.json"),copy.Journal,LedgerSize.Limit);
        var seed=copy.Origin==null?null:Add(Path.ChangeExtension(name,".origin"),copy.Origin,LedgerSize.Limit);
        var layer=copy.Layer==null?null:Add(Path.ChangeExtension(name,".paths.json"),copy.Layer,LayerLimit);
        Part? audio=null;
        using var song=music==null?null:new FileStream(ProjectSound813.AudioPath(sound),FileMode.Open,FileAccess.Read,FileShare.Read,65536);
        if(song!=null){
            LabFiles.CheckHandle(song);
            Check(song.Length is >0 and <=AudioLimit&&sound.AudioHash!=null,"工程音乐超过容量上限或缺少摘要。");
            audio=new(music!,checked((int)song.Length),sound.AudioHash);
            inputs.Add((audio,song));
        }
        return WriteVerified(output,new(1,copy.Title,sound.OffsetMs,sound.Song,chart,journal,seed,layer,audio),inputs);
    }
}

internal sealed partial class DeskStore
{
    // Only an accepted, locally picked .astudio supplies a destination.
    // Pin the parent throughout, and serialize the final comparison and replace
    // across all copies of Studio. An absent or edited original is a conflict.
    internal static ProjectPack813.Info WritePicked932(string path,ProjectPack813.Info original,DeskExports.FileSnapshot932 snapshot){
        string name=Path.GetFileName(path);
        if(!IsProject813(name))throw new InvalidDataException("只能写回选中的 .astudio 工程。");
        var pins=new List<SafeFileHandle>();
        string? temporary=null;
        try{
            var folder=PinPickedFolder91(path,name,pins);
            var pending=Path.Combine(folder,".astudio-"+Guid.NewGuid().ToString("N")+".part");
            ProjectPack813.Info result;
            using(var output=new FileStream(pending,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536)){
                temporary=pending;
                var read=ProjectPack813.WriteSnapshot932(output,snapshot);
                // Replay the committed snapshot off the UI thread before publication.
                _=InspectProject813(read,null);
                result=read.Meta;
            }
            string id=LabFiles.Digest(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
            using var gate=new Mutex(false,@"Local\AStudio-File-"+id);
            try{
                if(!gate.WaitOne(0))throw new IOException("另一窗口正在写回该工程，请稍后重试。");
            }catch(AbandonedMutexException){/* ownership passed to this thread */}
            try{
                using var prior=new FileStream(OpenPicked91(path,pins,replacing:true)!,FileAccess.Read,65536);
                if(!ProjectPack813.SamePackage91(prior,original))
                    throw new IOException("所选工程已在外部更新，已保留双方进度。");
                File.Replace(pending,path,null);
                temporary=null;
                return result;
            }finally{gate.ReleaseMutex();}
        }finally{
            try{if(temporary!=null)File.Delete(temporary);}
            finally{for(int i=pins.Count-1;i>=0;i--)pins[i].Dispose();}
        }
    }
}
