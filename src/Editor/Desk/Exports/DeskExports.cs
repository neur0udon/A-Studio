using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using CoreText=Chuni.Core.Text;

namespace AStudio;

// A chart becomes visible only after its same-stem receipt has been verified.
// The caller supplies a pre-existing lab folder, never a destination filename.
internal static partial class DeskExports
{
    const int Limit=LedgerSize.Limit;
    sealed record Probe(string Format,string Detected,int? Columns,int ShortRows);
    sealed record Receipt(int schema,string chart,string layout,string detectedLayout,string format,
        int? shortColumns,int shortRows,string sourceSHA256,string sha256,int size,Guid document,
        int revision,bool dirty,int undo,int redo,Entry[] history,string production,int formalCells);

    static void Require(bool ok,string reason){
        if(!ok)throw new ChartEditException("EXPORT",reason);
    }

    // Prevent a rename of the export folder or an ancestor during publication.
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,
        uint disposition,uint flags,IntPtr template);
    internal static string PinDirectory(string directory,List<SafeFileHandle> pins){
        var path=Path.TrimEndingDirectorySeparator(directory);
        Require(Path.IsPathFullyQualified(path)&&Path.GetFullPath(path)==path,"导出目录必须为规范绝对路径");
        LabFiles.GuardFolder(path);
        var parts=Path.GetRelativePath(LabFiles.RunRoot,path).Split(Path.DirectorySeparatorChar);
        Require(parts[0].ToLowerInvariant() is not ("inputs" or "tools" or "src" or "obj" or "bin" or "." or ".."),
            "只允许使用实验数据目录");
        void Hold(string p){
            var f=CreateFileW(p,0,3,IntPtr.Zero,3,0x02000000,IntPtr.Zero);
            pins.Add(f);
            if(f.IsInvalid||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("无法锁定导出目录");
        }
        string current=LabFiles.RunRoot;
        Hold(current);
        foreach(var segment in parts){
            Require(segment.TrimEnd(' ','.')==segment,"不接受路径别名");
            current=Path.Combine(current,segment);
            Hold(current);
        }
        LabFiles.GuardFolder(path);
        return path;
    }
    static FileStream Open(string path,bool create=false,bool staging=false){
        LabFiles.GuardFile(path);
        var file=create
            ?new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)
            :new FileStream(path,FileMode.Open,FileAccess.Read,staging?FileShare.Read|FileShare.Delete:FileShare.Read);
        try{
            LabFiles.CheckHandle(file);
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("导出文件为路径别名");
            return file;
        }catch{file.Dispose();throw;}
    }
    static byte[] Read(FileStream file){
        Require(file.Length is >0 and <=Limit,"导出文件大小异常");
        var bytes=new byte[(int)file.Length];
        file.Position=0;file.ReadExactly(bytes);
        return bytes;
    }
    static Probe Inspect(byte[] bytes,string layout,string? track=null,Frame? context=null){
        if(track!=null)DeskSeeds.VerifyWorking(track,bytes,context);
        var fresh=new Document(bytes).View;
        Require(fresh.Key.Hash==LabFiles.Digest(bytes)&&!fresh.Dirty&&fresh.Key.Revision==0,"导出回读不一致");
        if(layout=="B"){
            Require(fresh.Layout=="B"&&bytes.AsSpan().StartsWith("MGXC"u8)&&
                BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8))==4,"仅接受 MGXC 标记 4");
            var parsed=Chuni.Core.Binary.MgxcLayout.Inspect(bytes);
            parsed.ValidateBindings();
            return new("MGXC/4",fresh.Layout,null,parsed.Notes.Count(n=>n.Kind is 2 or 3 or 4));
        }
        Require(layout is "T" or "G"&&DeskSeeds.V2Header(bytes),
            "文本导出须保留 MGCF0 VERSION 2");
        var text=CoreText.MgcfDocument.Parse(bytes);
        int count=0,columns=layout=="T"?11:10;
        foreach(var row in text.Rows){
            if(row.Note is not {} n||n.Kind is not ("e" or "f" or "d"))continue;
            count++;
            Require(row.Fields.Count==columns,"文本短键列数与来源布局不符");
            Require(columns==11?(n.OptionValue==0&&row.Fields[10]=="0")||
                (track!=null&&(DeskSeeds.IsCopy(track)||DeskSeeds.IsSample(track)&&n.OptionValue==1&&DeskSeeds.KnownTail(row.Fields))):n.OptionValue==null,
                "文本短键尾列被修改或凭空补入");
        }
        // With no short rows, the same text can originate from either layout.
        // Never infer the lineage from other row types or the .mgxc extension.
        var detected=count==0?"V2":layout;
        bool blank=count==0&&fresh.Items.IsEmpty&&BlankSeed.TryRead(bytes,out var start,out _)&&start==layout;
        Require(fresh.Layout==(blank?layout:detected),"短键布局与独立重读不符");
        return new("MGCF0/V2",detected,count==0?null:columns,count);
    }
    static void VerifyHistory(Receipt ticket){
        Require(ticket.history.Length==ticket.revision,
            "导出日志来源或记录数不符");
        string track=DeskSeeds.Resolve(ticket.layout,ticket.sourceSHA256);
        var replay=Document.Working(DeskSeeds.Open(track));
        foreach(var e in ticket.history)replay.Replay(e);
        var frame=replay.View;
        Require(frame.Key.Hash==ticket.sha256&&frame.Layout==ticket.layout&&
                frame.UndoCount==ticket.undo&&frame.RedoCount==ticket.redo,"导出日志重放与图谱不一致");
    }
    static byte[] Encode(Receipt data)=>JsonSerializer.SerializeToUtf8Bytes(data,LabFiles.Json);
    static Receipt Decode(byte[] raw){
        var ticket=JsonSerializer.Deserialize<Receipt>(raw,LabFiles.Json)??throw new InvalidDataException("导出日志缺失");
        Require(raw.AsSpan().SequenceEqual(Encode(ticket))&&ticket.schema==1&&ticket.production=="LOCKED"&&
            ticket.formalCells==0,"导出日志格式或开放状态不符");
        return ticket;
    }
    internal static string Save(Document doc,string directory,byte[]? layer=null){
        ArgumentNullException.ThrowIfNull(doc);
        var pins=new List<SafeFileHandle>();
        try{
            string root=PinDirectory(directory,pins);
            var displayed=doc.View;
            var k=displayed.Key;
            string track=DeskSeeds.Resolve(displayed.Layout,doc.SourceHash);
            Require(displayed.Ledger.CanExport(displayed.Dirty),"此版本日志超过 64 MiB，请先保存完整工作台，再从副本恢复较早的版本。");
            string name=$"desk-{track}-r{k.Revision:D6}-{Guid.NewGuid():N}";
            string chart=Path.Combine(root,name+".mgxc");
            string journal=Path.ChangeExtension(chart,".journal.json");
            string pending=Path.Combine(root,name+".part"),pendingJournal=pending+".log";
            Entry[] history=[];
            using(var f=Open(pending,create:true)){
                doc.Exclusive(()=>{
                    if(!ReferenceEquals(displayed,doc.View))throw new ChartEditException("STALE","导出前修订已变化");
                    doc.SaveTo(f,k);
                    history=doc.History();
                });
            }
            using var pinnedData=Open(pending,staging:true);
            byte[] data=Read(pinnedData);
            Require(LabFiles.Digest(data)==k.Hash,"导出候选摘要不符");
            var probe=Inspect(data,displayed.Layout,track,displayed);
            var ticket=new Receipt(1,Path.GetFileName(chart),displayed.Layout,probe.Detected,probe.Format,
                probe.Columns,probe.ShortRows,doc.SourceHash,k.Hash,data.Length,k.Document,k.Revision,
                displayed.Dirty,displayed.UndoCount,displayed.RedoCount,history,"LOCKED",0);
            byte[] encoded=Encode(ticket);
            Require(encoded.Length==displayed.Ledger.ExportBytes(displayed.Dirty)&&encoded.Length<=Limit,"导出日志长度与预算不符");
            using(var file=Open(pendingJournal,create:true)){
                file.Write(encoded);file.Flush(true);
            }
            using var pinnedLog=Open(pendingJournal,staging:true);
            byte[] persisted=Read(pinnedLog);
            Require(persisted.AsSpan().SequenceEqual(encoded),"日志未完整写入");
            VerifyHistory(Decode(persisted));
            doc.Exclusive(()=>{
                if(!ReferenceEquals(displayed,doc.View))throw new ChartEditException("STALE","导出期间修订已变化");
                using var origin=HoldOrigin(chart,doc,track,true);
                File.Move(pendingJournal,journal,false);
                using var log=Open(journal);
                Require(Read(log).AsSpan().SequenceEqual(encoded),"日志发布后发生变化");
                if(layer!=null){
                    var extra=Path.ChangeExtension(chart,".paths.json");
                    using(var outputLayer=Open(extra,create:true)){
                        outputLayer.Write(layer);outputLayer.Flush(true);
                    }
                    using var proof=Open(extra);
                    Require(Read(proof).AsSpan().SequenceEqual(layer),"线稿副本校验未通过。");
                }
                File.Move(pending,chart,false);
                using var output=Open(chart);
                Require(Read(output).AsSpan().SequenceEqual(data),"导出文件发布后发生变化");
            });
            return chart;
        }finally{
            for(int i=pins.Count-1;i>=0;i--)pins[i].Dispose();
        }
    }
}
