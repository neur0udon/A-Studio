using LaneMap = System.Collections.Immutable.ImmutableSortedDictionary<int,AStudio.RowStyleR7>;

namespace AStudio;

internal sealed partial class PathBook {
    // "follow" belongs to exactly one preceding native edit. It either moves
    // a single existing project arrow, or records matching fractional offsets
    // for two native rows. It cannot append, delete, turn or recolor anything.
    static bool FollowPacketR8(InkPath[] put,Guid[] remove,OffsetR6[]? offsets)=>
        remove.Length==0&&(put.Length==1&&offsets is null or {Length:1}||
            put.Length==0&&offsets is {Length:2});

    Change ReviewFollowR8(Entry entry,InkPath[] put,Guid[] remove,OffsetR6[]? offsets,LaneMap next){
        Require(entry.Mode=="edit"&&entry.Changes.Length==(put.Length==1?1:2)&&
            FollowPacketR8(put,remove,offsets)&&edits.Count>0&&
            edits.Peek() is {Physical:true,Delta:0,Before.Length:0,After.Length:0});
        var step=edits.Peek();
        var ground=entry.Changes[0];
        int row=ground.Index;
        Require((uint)row<physicalCount&&ground.Before!=null&&ground.After!=null);
        var a=ground.Before!;var b=ground.After!;
        Require(a.Type is >=1 and <=4&&a.Kind==b.Kind&&a!=b);
        var before=step.Old.GetValueOrDefault(row);
        var after=next.GetValueOrDefault(row);
        Require((before with{Units=0})==default&&(after with{Units=0})==default&&
            OffsetFits91(b.X,b.Width,after.Units));
        if(put.Length==1){
            var changed=put[0];
            changed.Validate();
            Require(offsets==null||offsets[0].Row==row);
            Require(paths.ContainsKey(changed.Id));
            var old=paths[changed.Id];
            Require(ArrowGlyph.Valid(old.Pen)&&!old.IndependentR8&&(changed with{Nodes=old.Nodes})==old);
            var source=old.Nodes[0];
            Require(source.Tick==a.Tick&&source.Width==a.Width&&
                source.LaneX==Math.Round(a.X+before.Units/1_000_000d,6));
            var expected=source.WithLaneR6(b.X+after.Units/1_000_000d,b.Width) with{Tick=b.Tick};
            Require(changed.Nodes[0]==expected);
            return step with{Before=[old],After=put,Next=next};
        }
        var air=entry.Changes[1];
        int other=air.Index;
        Require((uint)other<physicalCount&&other!=row&&
            offsets![0].Row==Math.Min(row,other)&&offsets[1].Row==Math.Max(row,other)&&
            air.Before!=null&&air.After!=null);
        var from=air.Before!;var to=air.After!;
        Require(from==(a with{Kind=Variant.AirUC,X=from.X})&&to==(b with{Kind=Variant.AirUC,X=to.X}));
        var style=step.Old.GetValueOrDefault(other);
        int units=checked(after.Units+(b.X-to.X)*1_000_000);
        Require(style.Units==before.Units+(a.X-from.X)*1_000_000&&OffsetFits91(to.X,to.Width,units)&&
            next.GetValueOrDefault(other)==(style with{Units=units}));
        return step with{Next=next};
    }
}
