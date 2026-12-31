namespace AStudio;

internal static partial class DeskExports
{
    internal static void Test(string directory){
        LabFiles.GuardFolder(directory);
        var rows=new List<object>();
        var charts=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sessions=new HashSet<Guid>();
        int negativeChecks=0;
        byte[]? bareText=null;
        void Reject(Action test){
            try{test();}
            catch(ChartEditException e)when(e.Code=="EXPORT"){negativeChecks++;return;}
            throw new InvalidDataException("错误布局、缺失来源或错误日志未被拒绝");
        }
        foreach(string layout in new[]{"T","G","B"}){
            var origin=LabFiles.Source(layout);
            var doc=new Document(origin);
            var edit=new Controller(doc);
            var note=new Shape(Variant.FlickAuto,24000,8,4);
            Require(sessions.Add(doc.View.Key.Document)&&doc.View.Items.Length==39&&!doc.View.Dirty,"测试模板初始状态不符");
            byte[] Record(int revision,int undo,int redo,bool dirty,int shortRows){
                var before=doc.View;var meter=doc.Meter;
                string path=Save(doc,directory);
                Require(charts.Add(path)&&Path.GetExtension(path)==".mgxc"&&
                    ReferenceEquals(doc.View,before)&&doc.Meter==meter&&before.Dirty==dirty&&
                    before.Key.Revision==revision&&before.UndoCount==undo&&before.RedoCount==redo,
                    "导出覆盖、清除脏状态或改变了编辑历史");
                using var saved=Open(path);
                using var receipt=Open(Path.ChangeExtension(path,".journal.json"));
                var data=Read(saved);
                var log=Decode(Read(receipt));
                var expectedLayout=shortRows==0?"V2":layout;
                int? columns=layout=="B"||shortRows==0?null:layout=="T"?11:10;
                Require(log.chart==Path.GetFileName(path)&&log.layout==layout&&log.detectedLayout==expectedLayout&&
                    log.shortColumns==columns&&log.shortRows==shortRows&&log.size==data.Length&&
                    log.sha256==before.Key.Hash&&log.sha256==LabFiles.Digest(data)&&
                    log.document==before.Key.Document&&log.sourceSHA256==LabFiles.Digest(origin)&&
                    log.dirty==dirty&&log.revision==revision&&log.undo==undo&&log.redo==redo,"旁件来源、列数或修订不一致");
                var fresh=new Document(data).View;
                Require(fresh.Layout==expectedLayout&&fresh.Key.Document!=before.Key.Document&&
                    fresh.Items.Length==36+shortRows&&fresh.Key.Hash==log.sha256&&!fresh.Dirty,"导出实物重开失败");
                Require(shortRows==4?fresh.Items[39].Reference?.Short==note:!fresh.Items.Any(i=>i.Tick==24000),
                    "放置、撤销或重做结果错误");
                if(layout=="B"){
                    Require(log.format=="MGXC/4","标记 4 变更格式");
                }else{
                    Require(log.format=="MGCF0/V2"&&!data.AsSpan().StartsWith("MGXC"u8),"文本误转存为二进制");
                    var text=Chuni.Core.Text.MgcfDocument.Parse(data);
                    var added=text.Rows.Where(r=>r.Note?.Tick==24000).ToArray();
                    Require(added.Length==(shortRows==4?1:0),"短键行数不符");
                    if(shortRows==4){
                        string[] ten=["f","N","A","N","24000","8","4","8","0","0"];
                        Require(added[0].Fields.SequenceEqual(layout=="T"?ten.Append("0"):ten),
                            "FLICK A 十列与十一列尾字段不一致");
                    }
                }
                if(revision==1){
                    foreach(var wrong in new[]{"B","T","G"}.Where(l=>l!=layout))Reject(()=>Inspect(data,wrong));
                    Reject(()=>VerifyHistory(log with{sha256=doc.SourceHash}));
                    Reject(()=>VerifyHistory(log with{history=[]}));
                }
                rows.Add(new{log.chart,log.layout,log.revision,log.sha256,log.detectedLayout,
                    log.shortColumns,log.shortRows,log.dirty,log.undo,log.redo});
                return data;
            }

            edit.Add(note);
            var first=Record(1,1,0,true,4);
            edit.Undo();
            Require(Record(2,0,1,false,3).AsSpan().SequenceEqual(origin),"撤销后导出字节应等同固定模板");
            edit.Redo();
            Require(Record(3,1,0,true,4).AsSpan().SequenceEqual(first),"重做未复原首次放置");
            if(layout=="B")continue;

            int[] indices=doc.View.Items.Where(i=>i.Reference!=null).Select(i=>i.Index).ToArray();
            Require(indices.SequenceEqual(new[]{1,2,3,39}),"模板可操作集合变化");
            edit.Select(indices);edit.Delete();
            var stripped=Record(4,2,0,true,0);
            Require(doc.View.Layout==layout&&doc.View.AppendBlock=="TAIL","无短键后丢失来源布局");
            if(bareText!=null)Require(stripped.AsSpan().SequenceEqual(bareText),"去除全部短键后布局应不可区分");
            bareText=stripped;
            var unknown=new Document(stripped);
            Require(unknown.View.Layout=="V2"&&unknown.View.AppendBlock=="TAIL","无证据猜测文本布局");
            Reject(()=>Save(unknown,directory));
        }
        Require(rows.Count==11&&negativeChecks==14,"导出测试条数异常");
        LabFiles.Write(Path.Combine(directory,"export-checks.json"),
            new{verdict="PASS",production="LOCKED",formalCells=0,exports=rows.Count,negativeChecks,rows});
    }
}
