global using System.Collections.Immutable;
global using System.Text.Json;
global using ShortLab.Core.Editing;
using AStudio;

// The build extends temporary partial copies with a single pre-push hook.
// Both history directions use the existing candidate and sealed readback.
namespace ShortLab.Core.Editing
{
    internal sealed partial class LegacyImage
    {
        internal Frame Project(RevisionKey key,Slot[] slots,int undo,int redo,bool nativeLayers,int startColumns,HashSet<int>? originalLocks) {
            if(slots.Length!=Count)throw new InvalidDataException("物理记录数量不符");
            var overlap=LaneClaims.Protected(slots,originalLocks);
            var a=ImmutableArray.CreateBuilder<Item>(Count);
            string layout="B";string? appendBlock=null;int shortRows=0;
            void Row(long tick,int x,int width,string kind,Variant? variant,string location,string? blocked) {
                var slot=slots[a.Count];
                if(slot.Tick!=tick||slot.X!=x||slot.Width!=width)throw new InvalidDataException("物理时间偏移 "+location);
                Ref? r=null;
                if(slot.Short is {} n && !overlap[a.Count]){
                    if(n.IsNative){
                        if(!nativeLayers)throw new InvalidDataException("缺少新建分层记录的起点依据");
                        blocked=null;
                    }
                    if(n.Tick!=tick || n.X!=x || n.Width!=width || variant!=n.Kind || blocked!=null)
                        throw new InvalidDataException("物理映射偏移 "+location);
                    r=new Ref(key.Document,key.Revision,key.Hash,a.Count,n);
                    kind=n.Kind.ToString();
                }
                bool ground=nativeLayers&&!overlap[a.Count]&&slot.GroundTap;
                if(ground)blocked="原谱 TAP 只读，可在上方叠放 AIR";
                bool chain=nativeLayers&&slot.GroundChain;
                if(chain)blocked="原谱长条只读，可在同一位置叠放新音符";
                a.Add(new(a.Count,tick,x,width,kind,location,r,r==null?blocked??(overlap[a.Count]?"同拍轨道重叠":"非独立对象"):null){GroundTap=ground,GroundChain=chain});
            }
            if(b!=null){
                foreach(var n in b.Notes){
                    if(n.Kind is 2 or 3 or 4)shortRows++;
                    var variant=Shape.Lookup(n.Kind,n.Direction);
                    var name=n.Kind switch {1=>"TAP",2=>"ExTAP",3=>"FLICK",4=>"DAMAGE",5=>"HOLD",6=>"SLIDE",_=>"Kind"+n.Kind};
                    string? block=ProtectionDetails.Binary(n,variant!=null);
                    Row(n.Tick,n.Byte7,n.Width,name,variant,$"dat2 #{a.Count} @0x{n.Offset:X}",block);
                }
            } else {
                int columns=0;
                bool witness=false,protectedTail=false,terminated=false;
                foreach(var r in t!.Rows){
                    if(r.Note is not {} n)continue;
                    terminated=r.Ending.Length!=0;
                    if(n.Kind is "e" or "f" or "d"){
                        shortRows++;
                        var count=r.Fields.Count;
                        if(count is not (10 or 11) || columns!=0 && columns!=count)
                            throw new ChartEditException("TAIL","无法唯一确定短键尾列布局");
                        columns=count;
                        protectedTail|=count==11 && r.Fields[10]!="0" && !DeskSeeds.KnownTail(r.Fields);
                    }
                    var variant=Shape.Lookup(n.Kind,n.Direction);
                    string? block=ProtectionDetails.Text(n,r.Fields,variant!=null);
                    Row(n.Tick,n.X,n.Width,n.Kind+n.Direction,variant,$"行 {r.Number} · #{a.Count} @0x{r.ByteOffset:X}",block);
                    witness|=a[a.Count-1].Reference?.Short.Type is 2 or 3 or 4;
                }
                layout=columns switch {10=>"G",11=>"T",_=>"V2"};
                appendBlock=protectedTail||!witness?"TAIL":!terminated?"NO_EOL":null;
                if(Count==0&&BlankSeed.TryRead(data,out var original,out _)&&original is "T" or "G"){
                    layout=original;appendBlock=null;
                }
            }
            if(startColumns is 10 or 11 && Count>0 && shortRows==0 && slots.All(s=>s.Short?.IsNative==true)){
                layout=startColumns==11?"T":"G";
                appendBlock=null;
            }
            return new Frame(key,layout,a.MoveToImmutable(),undo,redo,false){
                AppendBlock=appendBlock,ShortRows=shortRows,NativeLayers=nativeLayers,WorkingCopy=originalLocks!=null
            };
        }
    }
    internal sealed partial class ShortSession
    {
        internal Frame Describe(){
            lock(gate)return readback.Project(Current,live.Slots(),past.Count,future.Count,nativeLayers,startColumns,originalLocks);
        }
        internal Document.Publication? Pending {get;set;}
        internal string? RequiredResult {get;set;}
        void VerifyResult(string digest,Image candidate,LegacyImage view,int undo,int redo,int size) {
            if(RequiredResult!=null && RequiredResult!=digest)
                throw new ChartEditException("REPLAY","重放候选与日志摘要不符");
            var pending=Pending??throw new InvalidOperationException("缺少文档发布事务");
            var key=new RevisionKey(document,checked(Revision+1),digest);
            pending.Prepare(view.Project(key,candidate.Slots(),undo,redo,nativeLayers,startColumns,originalLocks),size);
        }
    }
}

internal sealed partial class ReviewedSession
{
    internal (int Builds,int Reads) Meter {get {lock(gate)return (current.Builds,current.Reads);}}
    internal Frame Describe(){lock(gate)return current.Describe();}
    internal byte[] Snapshot(){lock(gate)return current.Snapshot();}
    internal void Commit(RevisionKey key,string mode,Op[] ops,Document.Publication pending){
        lock(gate){
            if(current.Pending!=null)throw new InvalidOperationException("已有未完成的提交");
            current.Pending=pending;
            try{
                switch(mode){
                    case "edit":Apply(key,ops);break;
                    case "undo":Undo(key);break;
                    case "redo":Redo(key);break;
                    default:throw new InvalidOperationException("无效的提交动作");
                }
            }finally{current.Pending=null;}
        }
    }
    internal void FailAfter(int count){lock(gate)current.FailAt=count;}
    internal void RequireResult(string? digest){lock(gate)current.RequiredResult=digest;}
    internal void SaveFixture(FileStream output,RevisionKey expected) {
        lock(gate){
            var c=Require(expected);
            var b=c.Bytes.AsSpan();
            if(!(b.StartsWith("MGXC"u8)&&BitConverter.ToUInt32(b[8..])==4 ||
                DeskSeeds.V2Header(b)))
                throw new ChartEditException("FORMAT","限已验证的实验模板");
            current.SaveCopy(output,expected);
        }
    }
}
