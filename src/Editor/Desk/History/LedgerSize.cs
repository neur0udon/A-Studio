namespace AStudio;

// Stored on the projected frame so any failure, including rejection by the size guard,
// leaves sizes and known FLICK sources exactly as they were before the gesture.
internal readonly partial record struct LedgerSize(string Track,long PrettyBody,long Compact,long Receipt,uint Directions)
{
    internal const int Limit=64*1024*1024;
    internal bool NearLimit=>Receipt>=Limit*85L/100;
    internal long Available=>Math.Max(0,Limit-Receipt);
    // Two persistent stacks of sizes only. Never keep an additional copy of the chart.
    private readonly record struct Extent(int Bytes,int Rows);
    private Extent Current {get;init;}
    private ImmutableStack<Extent> Past {get;init;}=ImmutableStack<Extent>.Empty;
    private ImmutableStack<Extent> Future {get;init;}=ImmutableStack<Extent>.Empty;
    internal long ExportBytes(bool dirty)=>Receipt-(dirty?1:0);
    internal bool CanExport(bool dirty)=>Current.Bytes<=Limit&&ExportBytes(dirty)<=Limit;
    internal const string Exhausted="历史容量不足，操作未提交。请保存工作台，使用副本恢复较早的版本。";
    internal bool CanWalk(Frame f,bool undo){
        var stack=undo?Past:Future;
        if(stack.IsEmpty)return false;
        if(!NearLimit&&Compact<Limit*85L/100&&stack.Peek().Bytes<=Limit)return true;
        var target=stack.Peek();
        int shift=undo?-1:1;
        var key=f.Key with{Revision=checked(f.Key.Revision+1)};
        var next=f with{Key=key,ShortRows=target.Rows,UndoCount=f.UndoCount+shift,RedoCount=f.RedoCount-shift};
        // Both hash strings have the same fixed width in every revision.
        var e=new Entry(key.Revision,key.Hash,key.Hash,undo?"undo":"redo",[]);
        var estimate=Append(next,e,target.Bytes,true);
        return estimate.CanExport(false)&&estimate.Compact<=Limit;
    }
    static uint Flag(Shape? shape)=>shape?.Kind switch{
        Variant.FlickLeft=>1u<<(shape.Width-1),
        Variant.FlickRight=>1u<<(shape.Width+15),
        _=>0
    };
    internal static LedgerSize Initial(Frame first,string source,int size){
        string track=DeskSeeds.TrackOf(first.Layout,source);
        uint seen=0;
        foreach(var n in first.Items)seen|=Flag(n.Reference?.Short);
        return new(track,0,2,DeskExports.Header(first,track,size),seen){Current=new(size,first.ShortRows)};
    }
    internal LedgerSize Append(Frame next,Entry operation,int size,bool replaying){
        uint seen=Directions;
        foreach(var change in operation.Changes){
            uint bit=Flag(change.After);
            if(bit!=0&&change.Index==-1&&(Directions&bit)==0)
                throw new ChartEditException("FLICK_SOURCE","未找到同方向、同宽度的既有 FLICK 来源。请先放 A 再改向。");
            seen|=bit;
        }
        bool first=operation.Revision==1;
        long pretty=checked(PrettyBody+DeskExports.EntryBody(operation,first));
        long compact=checked(Compact+Vault.EntryBytes(operation)+(first?0:1));
        long receipt=checked(pretty+DeskExports.Header(next,Track,size));
        // Existing A11 saves can be larger than a pretty export. Opening those ledgers
        // must not present an intact old archive as a partial recovery.
        if(!replaying&&(receipt>Limit||compact>Limit||size>Limit))
            throw new ChartEditException("HISTORY_FULL",Exhausted);
        var target=new Extent(size,next.ShortRows);
        var past=Past;var future=Future;
        switch(operation.Mode){
            case "edit":past=past.Push(Current);future=ImmutableStack<Extent>.Empty;break;
            case "undo" when !past.IsEmpty&&past.Peek()==target:
                past=past.Pop();future=future.Push(Current);break;
            case "redo" when !future.IsEmpty&&future.Peek()==target:
                future=future.Pop();past=past.Push(Current);break;
            default:throw new InvalidDataException("历史容量与目标版本不符");
        }
        return new(Track,pretty,compact,receipt,seen){Current=target,Past=past,Future=future};
    }
}

internal static partial class DeskExports
{
    // The existing V1 receipt stays byte-compatible. The saved value false takes
    // one more UTF-8 byte than true, so budget for a save before the next export.
    internal static int Header(Frame view,string track,int size){
        var key=view.Key;string layout=view.Layout;
        bool binary=layout=="B";int rows=view.ShortRows;
        string name=$"desk-{track}-r{key.Revision:D6}-{Guid.Empty:N}.mgxc";
        return Encode(new Receipt(1,name,layout,!binary&&rows==0?"V2":layout,binary?"MGXC/4":"MGCF0/V2",
            binary||rows==0?null:layout=="T"?11:10,rows,key.Hash,key.Hash,size,key.Document,
            key.Revision,false,view.UndoCount,view.RedoCount,[],"LOCKED",0)).Length;
    }
    static int Sample(Entry[] entries)=>JsonSerializer.SerializeToUtf8Bytes(new{history=entries},LabFiles.Json).Length;
    static readonly int Empty=Sample([]);
    // The closing newline and indentation are shared. Calibrate once from the exact
    // serializer instead of assuming line endings or counting UTF-16 characters.
    static readonly int Join=Shared();
    static int Shared(){
        Entry one=new(1,"a","b","undo",[]);
        return Sample([one,one])-2*Sample([one])+Empty;
    }
    internal static int EntryBody(Entry record,bool first)=>Sample([record])-Empty+(first?0:Join);
}
