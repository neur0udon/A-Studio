using ShortLab.Core.Text;
using ShortLab.Core.Binary;
using System.Globalization;
namespace ShortLab.Core.Editing;

// Internal only. No application-facing registration or user-selected save path.
internal sealed record Shape(Variant Kind,long Tick,int X,int Width)
{
    internal bool IsNative => Kind is Variant.Tap or Variant.AirUC;
    internal byte Type => ShortCodes.Get(Kind).Type;
    internal string Token => ShortCodes.Get(Kind).Token;
    internal string Dir => ShortCodes.Get(Kind).Dir;
    internal byte Direction => ShortCodes.Get(Kind).Direction;
    internal static Variant? Lookup(string type,string dir)=>ShortCodes.From(type,dir);
    internal static Variant? Lookup(byte type,byte dir)=>ShortCodes.From(type,dir);
    internal void Validate(){
        _=Type;
        if(Tick>1_000_000_000 || Tick<0 || X is <0 or >15 || Width is <1 or >16 || X+Width>16)
            throw new ChartEditException("BOUNDS","outside the shared 16-lane editor range");
    }
}
// All physical rows occupy lanes, even when Short is null (protected).
internal sealed record Slot(long Tick,int X,int Width,Shape? Short,bool GroundTap=false){
    // Original byte offset or original text line. Zero denotes an insertion.
    internal int Origin {get;init;}
    internal bool GroundChain {get;init;}
    internal Variant? ClaimKind=>GroundTap||GroundChain?Variant.Tap:Short?.Kind;
}

internal static class Policy
{
    internal static Shape? Text(Note n,IReadOnlyList<string> f,bool child,int sourceLine,bool classifyTap=false){
        var kind=Shape.Lookup(n.Kind,n.Direction);
        if(kind is Variant.Tap or Variant.AirUC && (sourceLine!=0 || f.Count!=11) && !(classifyTap&&kind==Variant.Tap))return null;
        if(kind==null || n.Depth!=0 || n.ParentLine!=null || child || n.LongAttr!="N" || n.ExAttr!="N" ||
           n.Timeline!=0 || n.Height.Token!="8" || n.Variation!=0 ||
           f.Count is not (10 or 11) || f[0]!=n.Kind || f[1]!="N" || f[2]!=n.Direction || f[3]!="N" ||
           f[7]!="8" || f[8]!="0" || f[9]!="0" ||
           (f.Count==10 ? n.OptionValue!=null : n.OptionValue!=0 || f[10]!="0")) return null;
        return Valid(new Shape(kind.Value,n.Tick,n.X,n.Width));
    }
    internal static Shape? Binary(RawNote n,bool child,bool classifyTap=false){
        var kind=Shape.Lookup(n.Kind,n.Direction);
        if(kind is Variant.Tap or Variant.AirUC && n.Offset!=0 && !(classifyTap&&kind==Variant.Tap))return null;
        if(kind==null || child || n.Phase!=0 || n.Modifier!=0 || n.Byte5!=0 ||
           n.Variation!=0 || n.HeightWord!=80 || n.Axis!=0 || n.Extra!=null)return null;
        return Valid(new Shape(kind.Value,n.Tick,n.Byte7,n.Width));
    }
    static Shape? Valid(Shape value){
        try {value.Validate();return value;}catch(ChartEditException){return null;}
    }
}

internal sealed partial class MgcfEditor
{
    internal IChartCommand<State>[] Commands()=>history.Commands();
    internal void Traverse(IChartCommand<State>[] commands,bool undo,int failAt)=>
        CommandHistory<State>.Replay(state,commands,undo,failAt);
    // Removing a separator can turn two literal line endings into one CRLF.
    // Catch that before serializing the candidate, without normalizing any retained row.
    internal void CheckBoundaries(){
        var rows=state.Rows;
        for(int i=1;i<rows.Count;i++){
            if(rows[i-1].Ending=="\r" && rows[i].Kind==RowKind.Blank && rows[i].Ending=="\n")
                throw new ChartEditException("EOL_JOIN","would collapse a protected blank line");
        }
    }
    internal MgcfEditor Fork()=>new(new(state.HasBom,[..state.Rows],state.DefaultEnding));
    internal Slot[] Slots(){
        var rows=CollectNoteRowIndices();
        return rows.Select((ix,i)=>{
            var r=state.Rows[ix];var n=r.Note!;
            bool child=i+1<rows.Count && state.Rows[rows[i+1]].Note!.Depth>0;
            return new Slot(n.Tick,n.X,n.Width,Policy.Text(n,r.Fields,child,r.Number),
                r.Number!=0&&n.Kind=="t"&&Policy.Text(n,r.Fields,child,r.Number,true)?.Kind==Variant.Tap){
                    Origin=r.Number,GroundChain=n.Kind is ("h" or "s")&&n.LongAttr is ("BG" or "ST" or "LC" or "EN")
                };
        }).ToArray();
    }
    // Freeze the format before sorting the transaction. Dropping one of two
    // conflicting templates must not turn an ambiguous source into a valid one.
    internal int AppendColumns(Slot[] slots,bool[] overlap,ISet<int> deleted){
        int columns=0,ordinal=0;
        bool witnessed=false;
        foreach(var row in state.Rows){
            if(row.Note is not { } note)continue;
            int index=ordinal++;
            if(note.Kind is not ("e" or "f" or "d"))continue;
            int count=row.Fields.Count;
            if(count is not (10 or 11) || (columns!=0 && columns!=count) ||
                (count==11 && row.Fields[10]!="0" && !AStudio.DeskSeeds.KnownTail(row.Fields)))
                throw new ChartEditException("TAIL","ambiguous or non-default short-note columns");
            columns=count;
            if(!witnessed && !deleted.Contains(index) && slots[index].Short!=null &&
                !overlap[index])witnessed=true;
        }
        if(!witnessed)throw new ChartEditException("TAIL","no surviving independent short-note template");
        return columns;
    }
    internal void Change(int? index,Shape? value,int appendColumns){
        static string N(long n)=>n.ToString(CultureInfo.InvariantCulture);
        var indices=CollectNoteRowIndices();
        if(index is int i){
            int ix=indices[i];
            var r=state.Rows[ix];var n=r.Note!;
            if(value is null){
                history.Execute(new DeleteRowCommand(ix,r,new("ShortDelete",EditCategory.AddDelete,$"#{i}")),state);
                return;
            }
            var fields=r.Fields.ToArray();
            if(n.Tick!=value.Tick)fields[4]=N(value.Tick);
            if(n.X!=value.X)fields[5]=N(value.X);
            if(n.Width!=value.Width)fields[6]=N(value.Width);
            if(n.Direction!=value.Dir)fields[2]=value.Dir;
            var note=n with{Tick=value.Tick,X=value.X,Width=value.Width,Direction=value.Dir};
            var replacement=new Row(r.Number,r.ByteOffset,r.Section,r.Kind,fields,r.Ending,note,null);
            history.Execute(new ReplaceRowCommand(ix,r,replacement,new("ShortMove",EditCategory.VariableLength,$"#{i}")),state);
            return;
        }
        var v=value!;
        int insert;
        if(indices.Count==0){
            if(!AStudio.BlankSeed.TryRead(BuildBytes(),out var layout,out _)||
               layout is not ("T" or "G")||appendColumns!=(layout=="T"?11:10))
                throw new ChartEditException("NO_TEMPLATE","need an exact empty origin");
            insert=state.Rows.Count;
        }else insert=indices[^1]+1;
        var prev=state.Rows[insert-1];
        if(prev.Ending.Length==0)throw new ChartEditException("NO_EOL","append would change preceding record");
        if(appendColumns is not (10 or 11))throw new ChartEditException("TAIL","unverified source template");
        // Both fixed text controls use eleven columns for TAP and AIR,
        // including G whose e/f/d rows alone are reduced to ten columns.
        int? option=v.IsNative||appendColumns==11?0:null;
        var added=new Note(v.Token,0,null,"N",v.Dir,"N",v.Tick,v.X,v.Width,new ExactDecimal("8"),0,0,option);
        string[] tokens=[v.Token,"N",v.Dir,"N",N(v.Tick),N(v.X),N(v.Width),"8","0","0"];
        if(option.HasValue)tokens=[..tokens,"0"];
        var row=new Row(0,0,Section.Notes,RowKind.Note,tokens,prev.Ending,added,null);
        history.Execute(new InsertRowCommand(insert,row,null,null,new("ShortAdd",EditCategory.AddDelete,v.Token)),state);
    }
}

internal sealed partial class MgxcEditor
{
    internal IChartCommand<State>[] Commands()=>history.Commands();
    internal void Traverse(IChartCommand<State>[] commands,bool undo,int failAt)=>
        CommandHistory<State>.Replay(state,commands,undo,failAt);
    internal MgxcEditor Fork()=>new(new(state.Marker,[..state.Chunks],[..state.Metadata],[..state.Masks],[..state.Events],[..state.Notes]));
    internal Slot[] Slots()=>state.Notes.Select((n,i)=>{
        bool child=i+1<state.Notes.Count&&state.Notes[i+1].Phase is >=2 and <=5;
        return new Slot(n.Tick,n.Byte7,n.Width,Policy.Binary(n,child),
            n.Offset!=0&&n.Kind==1&&Policy.Binary(n,child,true)?.Kind==Variant.Tap){
                Origin=n.Offset,GroundChain=n.Kind is (5 or 6)&&n.Phase is >=1 and <=5
            };
    }).ToArray();
    internal void Change(int? index,Shape? value){
        if(index is int i){
            var old=state.Notes[i];
            if(value is null){
                history.Execute(new DeleteNoteCommand(i,old,new("ShortDelete",EditCategory.AddDelete,$"#{i}")),state);
                return;
            }
            var updated=old with { Tick=checked((uint)value.Tick),Byte7=checked((byte)value.X),
                Width=checked((byte)value.Width),Direction=value.Direction };
            history.Execute(new ReplaceNoteCommand(i,old,updated,new("ShortMove",EditCategory.FixedLength,$"#{i}")),state);
            return;
        }
        var v=value!;
        var added=new RawNote(0,v.Type,0,v.Direction,0,0,0,checked((byte)v.Width),checked((byte)v.X),80,checked((uint)v.Tick),0,null);
        history.Execute(new InsertNoteCommand(state.Notes.Count,added,new("ShortAdd",EditCategory.AddDelete,v.Token)),state);
    }
}
