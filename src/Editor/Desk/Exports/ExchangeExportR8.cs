using Microsoft.Win32.SafeHandles;
using System.Text;

namespace AStudio;

internal static partial class DeskExports
{
    // The dialog owns a single inspected revision. Changing a path or undoing
    // a short-key edit invalidates it, even if the byte hash happens to match.
    internal sealed class ExchangePlanR8 {
        readonly Document doc;
        readonly Frame frame;
        readonly PathBook owner;
        readonly string track;
        readonly int serial;
        readonly int? soundOffset;
        readonly string? pathDigest,outputDigest;
        internal MargreteResult Result{get;}
        internal ExchangePlanR8(DeskSession session,PathBook book,bool addBases=false){
            doc=session.Doc;frame=doc.View;track=session.Track;owner=book;serial=book.Serial;
            Require(frame.Layout=="B"&&DeskSeeds.Resolve(frame.Layout,doc.SourceHash)==track,"仅可检查当前的二进制工程。");
            pathDigest=LayerDigest(session);
            DeskSeeds.VerifyWorking(track,doc.Snapshot(frame.Key),frame);
            soundOffset=session.ProjectOffset813;
            Result=PrepareCopy(doc,book.Current,book.LanesR6,addBases,book.TimingLines81,soundOffset);
            outputDigest=Result.File==null?null:LabFiles.Digest(Result.File);
            Require(Result.Source==frame.Key.Hash&&Result.Revision==frame.Key.Revision,"检查时工程已改变。");
        }
        internal static MargreteResult PrepareCopy(Document doc,InkPath[] paths,
            System.Collections.Immutable.ImmutableSortedDictionary<int,RowStyleR7> lanes,bool addBases,
            string[]? timing,int? offset){
            var table=timing==null?null:TempoText81.Parse(timing);
            var result=MargreteExchange.CreateClock813(doc,paths,lanes,addBases,table?.ClockTempos813);
            if(table!=null&&result.File is {} file){
                try{
                    result=result with{File=table.BaseBpm813.HasValue?MargreteTiming81.ReplaceMotion813(file,table):
                        MargreteTiming81.Replace(file,table.Tempos,table.Meters)};
                }catch(InvalidDataException ex){
                    result=result with{File=null,Errors=result.Errors+1,
                        Details=[new MargreteIssue(true,-1,"BPM",ex.Message),..result.Details]};
                }
            }
            if(offset is int ms&&result.File is {} output)
                result=result with{File=MargreteBinary.OffsetCopy813(output,ms)};
            return result;
        }
        string? LayerDigest(DeskSession session)=>owner.Export(session) is {} payload?LabFiles.Digest(payload):null;
        void Verify(DeskSession session,PathBook book){
            Require(ReferenceEquals(doc,session.Doc)&&ReferenceEquals(doc.View,frame)&&track==session.Track&&
                ReferenceEquals(book,owner)&&serial==book.Serial&&soundOffset==session.ProjectOffset813&&pathDigest==LayerDigest(session),
                "工程已变化，请重新打开互通检查。");
            Require(Result.File==null?outputDigest==null:LabFiles.Digest(Result.File)==outputDigest,
                "互通候选与检查时不一致，请重新检查。");
        }
        internal byte[] HddSnapshot(DeskSession session,PathBook book){
            Verify(session,book);
            Require(Result.File!=null&&Result.Output>0,"请先完成互通检查并确认谱面含有物件。");
            Require(!Result.LooseArrows,"有 AIR 缺少地面挂靠。请回到互通检查，修正位置或仅在副本补 Tap。");
            return Result.File!.ToArray();
        }
        internal string Publish(DeskSession session,PathBook book,string directory){
            var pins=new List<SafeFileHandle>();
            try{
                string root=PinDirectory(directory,pins);
                string file=Path.Combine(root,$"margrete-r{frame.Key.Revision:D6}-{Guid.NewGuid():N}");
                string report=file+".txt",chart=file+".mgxc";
                var message=Encoding.UTF8.GetBytes(Result.Report());
                Verify(session,book);
                using var proof=Stage(report,message);
                using var data=Result.File==null?null:Stage(chart,Result.File);
                doc.Exclusive(()=>{
                    Verify(session,book);
                    // A complete diagnostic is always available before the MGXC
                    // becomes visible. No project sidecars belong to this copy.
                    Commit(report,message);
                    if(Result.File is {} bytes)Commit(chart,bytes);
                });
                return Result.File==null?report:chart;
            }finally{for(int i=pins.Count-1;i>=0;i--)pins[i].Dispose();}
        }
        static FileStream Stage(string target,byte[] bytes){
            string file=target+".part";
            using(var output=Open(file,create:true)){output.Write(bytes);output.Flush(true);}
            var check=Open(file,staging:true);
            try{
                Require(Read(check).AsSpan().SequenceEqual(bytes),"互通文件写入校验未通过。");
                return check;
            }catch{check.Dispose();throw;}
        }
        static void Commit(string target,byte[] bytes){
            File.Move(target+".part",target,false);
            using var result=Open(target);
            Require(Read(result).AsSpan().SequenceEqual(bytes),"互通文件发布后校验未通过。");
        }
    }
}
