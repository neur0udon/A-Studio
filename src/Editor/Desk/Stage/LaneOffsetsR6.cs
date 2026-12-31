using LaneMap = System.Collections.Immutable.ImmutableSortedDictionary<int,AStudio.RowStyleR7>;

namespace AStudio;

// Sparse per-row project properties. Lean is -1, 0, +1 relative to a
// native straight Up. All properties follow the same physical row.
internal readonly record struct RowStyleR7(int Units,int Lean){
    internal bool Inverted{get;init;}
}

internal sealed partial class PerspectiveData {
    LaneMap laneOffsetsR6=LaneMap.Empty;
    internal void SetLanesR6(LaneMap map)=>laneOffsetsR6=map;
    internal double LaneXR6(int index){
        var anchor=Frame.Items[index].X;
        return laneOffsetsR6.TryGetValue(index,out var part)?Math.Round(anchor+part.Units/1_000_000d,6):anchor;
    }
    internal string? ArrowDirectionR7(int index){
        if((uint)index>=Frame.Items.Length)return null;
        string raw=PhysicalSkin.Direction(Frame,index,Frame.Items[index].Kind);
        string? native=NoteSkin.AirDirection(Variants.TryGetValue(index,out var v)?v:null,raw);
        if(native!="UC"||!laneOffsetsR6.TryGetValue(index,out var style))return native;
        return style.Lean switch{-1=>"UL",1=>"UR",_=>"UC"};
    }
    internal bool ArrowInvertedR8(int index)=>PhysicalSkin.Inverted(Frame,index)||
        laneOffsetsR6.TryGetValue(index,out var style)&&style.Inverted;
    internal M11.Node VisibleNodeR6(int index){
        var n=Chart!.Physical[index];
        return laneOffsetsR6.Count==0?n:n with{X=(float)LaneXR6(index)};
    }
}

internal sealed partial class Document {
    // An edit has already been validated by the native journal. Do not clone
    // the entire ledger for every pointer release.
    internal Entry LastEntryR6 {get{lock(gate)return ledger[^1];}}
}

internal sealed partial class PathBook {
    // Omit neutral properties so R6/R7 journals still round-trip byte for byte.
    internal sealed record OffsetR6(int Row,int Units){
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int Lean{get;init;}
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public bool Inverted{get;init;}
    }
    internal LaneMap LanesR6 {get;private set;}=LaneMap.Empty;
    int physicalCount;
    static int Delta(Entry e)=>e.Changes.Sum(c=>c.Before==null?1:c.After==null?-1:0);
    static int InitialCount(int size,Entry[] journal){
        var back=new Stack<int>();var ahead=new Stack<int>();
        foreach(var e in journal){
            if(e.Mode=="edit"){back.Push(Delta(e));ahead.Clear();}
            else if(e.Mode=="undo")ahead.Push(back.Pop());
            else if(e.Mode=="redo")back.Push(ahead.Pop());
        }
        return checked(size-back.Sum());
    }
    // Old desk files encode a positive sub-lane adjustment. An integral
    // displacement may now also position a key outside the native sixteen
    // lanes. Keep every native row intact for undo and interoperable snapshots.
    static bool ValidUnits91(int value)=>value is >=0 and <1_000_000||
        value is >=-1_040_000_000 and <=1_040_000_000&&value%1_000_000==0;
    static bool OffsetFits91(double x,double width,int units)=>
        ValidUnits91(units)&&(units is >0 and <1_000_000?x+width<16:
            Math.Abs(x+width*.5+units/1_000_000d)<=1024);
    static void CheckRows(Frame frame,LaneMap map){
        foreach(var (row,style) in map){
            Require((uint)row<frame.Items.Length&&ValidUnits91(style.Units)&&
                style.Lean is >=-1 and <=1&&style!=default);
            var item=frame.Items[row];
            if(style.Lean!=0||style.Inverted)Require(item.Reference?.Short.Kind==Variant.AirUC||
                item.Reference==null&&item.Kind is ("Kind7" or "aUC"));
            // Without a journal, overlapping short notes may all be read-only.
            // The digest-bound original row may display its stored fraction.
            // SetOffsetR6 still enforces an editable Ref on every new edit.
            Require((item.Reference!=null||item.Kind is "TAP" or "Kind7" or "tN" or "aUC" or
                "ExTAP" or "FLICK" or "DAMAGE" or "eU" or "eD" or "eC" or "eL" or "eR" or
                "eRL" or "eRR" or "eIO" or "eOI" or "fA" or "fL" or "fR" or "fN" or "dN")&&
                item.X>=0&&item.Width is >=1 and <=16&&item.X<=16-item.Width&&OffsetFits91(item.X,item.Width,style.Units));
        }
    }
    static LaneMap ApplyOffsets(LaneMap old,OffsetR6[]? input,int size,bool patch){
        if(input==null)return old;
        Require(input.Length>0);
        int last=-1;
        foreach(var row in input){
            Require(row.Row>last&&row.Row<size&&ValidUnits91(row.Units));
            var style=new RowStyleR7(row.Units,row.Lean){Inverted=row.Inverted};
            Require(row.Lean is >=-1 and <=1&&(style!=default||patch&&old.ContainsKey(row.Row)));
            old=style==default?old.Remove(row.Row):old.SetItem(row.Row,style);
            last=row.Row;
        }
        return old;
    }
    // Row indices are local to a single native revision. Deleting an earlier
    // row shifts survivors. SetEx is a drop followed by an append at the end.
    LaneMap Project(Entry e,int size){
        if(LanesR6.IsEmpty)return LanesR6;
        var map=LanesR6;
        var removed=e.Changes.Where(c=>c.After==null).Select(c=>c.Index).Order().ToArray();
        foreach(var c in e.Changes)
            if(c is {Before:not null,After:{} a}&&a.X+a.Width>=16&&map.TryGetValue(c.Index,out var style)&&
               style.Units is >0 and <1_000_000){
                var edge=style with{Units=0};
                map=edge==default?map.Remove(c.Index):map.SetItem(c.Index,edge);
            }
        if(removed.Length==0)return map;
        var moved=LaneMap.Empty.ToBuilder();
        int delta=0;
        bool exchange=e.Changes is [{Before:{} b,After:null},{Before:null,After:{} after}]&&
            (b with{Kind=after.Kind})==after;
        foreach(var (row,part) in map){
            while(delta<removed.Length&&removed[delta]<row)delta++;
            if(delta<removed.Length&&removed[delta]==row){
                if(exchange)moved.Add(size-1,part);
            }else moved.Add(row-delta,part);
        }
        return moved.ToImmutable();
    }
    internal void Native(Entry entry){
        if(Error!=null)return;
        if(entry.Mode=="edit"){
            int delta=Delta(entry);
            int size=checked(physicalCount+delta);
            var next=Project(entry,size);
            edits.TryPeek(out var prior);
            var order=(prior?.RowOrder??System.Collections.Immutable.ImmutableList.CreateRange(
                Enumerable.Repeat(0,physicalCount))).ToBuilder();
            // Edits use pre-delete row indices. Drops compact the surviving
            // rows, then additions (including EX conversions) are appended.
            int stamp=edits.Count+1;
            foreach(var c in entry.Changes)
                if(c is {Before:not null,After:not null})order[c.Index]=stamp;
            foreach(int row in entry.Changes.Where(c=>c.After==null).Select(c=>c.Index).OrderDescending())
                order.RemoveAt(row);
            foreach(var c in entry.Changes)if(c.Before==null)order.Add(stamp);
            edits.Push(new Change([],[],LanesR6,next,true,delta){
                PathOrder=prior?.PathOrder??System.Collections.Immutable.ImmutableDictionary<Guid,int>.Empty,
                AutoTails=prior?.AutoTails??System.Collections.Immutable.ImmutableHashSet<Guid>.Empty,
                RowOrder=order.ToImmutable()
            });
            future.Clear();
            LanesR6=next;physicalCount=size;
            return;
        }
        Require(entry.Mode is "undo" or "redo");
        bool reverse=entry.Mode=="undo";
        var from=reverse?edits:future;
        var to=reverse?future:edits;
        Require(from.Count>0&&from.Peek().Physical);
        var op=from.Pop();
        LanesR6=reverse?op.Old:op.Next;
        physicalCount+=reverse?-op.Delta:op.Delta;
        to.Push(op);
        // A single native deletion can also own complete project segments.
        // Recover them even when the last log records are native undo/redo.
        if(op.Before.Length!=0||op.After.Length!=0){
            ApplyPathsR7(op,reverse);
            Refresh();
        }
    }
    internal bool NeedsOffsetR6(int row,PenNode site,out OffsetR6 offset){
        int units=(int)Math.Round((site.LaneX-site.X)*1_000_000d);
        LanesR6.TryGetValue(row,out var current);
        offset=new(row,units){Lean=current.Lean,Inverted=current.Inverted};
        return units!=current.Units;
    }
    // Publish a verified fraction before the checkpoint can save its integer
    // anchor. IO errors keep the full edit available for a subsequent retry.
    string PreparedR6=>Path.Combine(Root,"pending-"+prefix+"attach.part");
    Action? flushAnchorR6;
    internal bool OffsetPendingR6=>flushAnchorR6!=null;
    void CommitPreparedR6(string name){
        LabFiles.GuardFile(name);
        File.Move(PreparedR6,name,false);
    }
    void FinishOffsetR6(){
        if(flushAnchorR6 is not {} flush)return;
        using var pin=Pin(PreparedR6,true);
        Require(LabFiles.Digest(Bytes(pin))==lastHash);
        flush();
        CommitPreparedR6(FileName(latest));
        flushAnchorR6=null;
    }
    internal void SetOffsetR6(DeskSession session,OffsetR6 offset,Action? saveAnchor=null){
        var frame=session.Doc.View;
        Require(frame.Items.Length==physicalCount&&
            (uint)offset.Row<physicalCount&&frame.Items[offset.Row].Reference!=null);
        if(offset.Lean!=0||offset.Inverted)Require(frame.Items[offset.Row].Reference!.Short.Kind==Variant.AirUC);
        Require(OffsetFits91(frame.Items[offset.Row].X,frame.Items[offset.Row].Width,offset.Units));
        Publish(session,saveAnchor!=null?"attach":"edit",[],[],[offset],saveAnchor);
    }
}
