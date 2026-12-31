using Chuni.Core.Binary;
using Chuni.Core.Text;
using System.Globalization;
namespace M11;

public sealed partial class WorkDocument
{
    // Each mutation must pass an independent read of both images before it
    // can affect the scene, undo cursor, or any future export.
    static void CheckDiff(Snapshot prior,Snapshot next,Change[] group)
    {
        static void Require(bool ok){
            if(!ok)throw new InvalidDataException("实际差异超出本组选定的标题或独立 TAP");
        }
        var before=prior.Bytes;var after=next.Bytes;
        var changes=group.ToDictionary(c=>c.Index);
        var title=group[0].Title;
        if(title!=null)Require(next.Title==title);
        foreach(var c in group)if(c.After!=null)Require(next.Taps.TryGetValue(c.Index,out var n) && n==c.After);
        var added=group.Where(c=>c.Before==null && c.After!=null).ToArray();
        int delta=added.Length-group.Count(c=>c.Before!=null && c.After==null);
        Require(next.Chart.Info.Records==prior.Chart.Info.Records+delta && next.Taps.Count==prior.Taps.Count+delta);
        if(prior.Image.Binary is {} a){
            var b=next.Image.Binary!;
            Require(a.Marker==4 && b.Marker==4 && a.Masks.SequenceEqual(b.Masks));
            Require(a.Chunks.Count==b.Chunks.Count && a.Notes.Count+delta==b.Notes.Count);
            for(int i=0;i<a.Chunks.Count;i++){
                var x=a.Chunks[i];var y=b.Chunks[i];Require(x.Tag==y.Tag);
                if(x.Tag=="meta" && title!=null){
                    var u=a.Metadata.Single(p=>p.Tag=="titl");var v=b.Metadata.Single(p=>p.Tag=="titl");
                    Require(before.AsSpan(x.Offset+8,u.Offset-x.Offset-8).SequenceEqual(after.AsSpan(y.Offset+8,v.Offset-y.Offset-8)));
                    int s=u.Field.Offset+4+u.Field.Extra.Length,t=v.Field.Offset+4+v.Field.Extra.Length;
                    Require(before.AsSpan(s,x.Offset+8+x.Length-s).SequenceEqual(after.AsSpan(t,y.Offset+8+y.Length-t)));
                }else if(x.Tag=="dat2" && title==null){
                    Require(x.Length+20*delta==y.Length);
                }else Require(before.AsSpan(x.Offset,8+x.Length).SequenceEqual(after.AsSpan(y.Offset,8+y.Length)));
            }
            int k=0;
            var records=a.Notes;var result=b.Notes;
            for(int i=0;i<records.Count;i++){
                var expected=records[i] with{Offset=0};
                if(changes.TryGetValue(i,out var change)){
                    if(change.After is not {} note)continue;
                    expected=expected with{Tick=(uint)note.Tick,Byte7=(byte)note.X,Width=(byte)note.Width,Axis=(uint)note.Axis};
                }
                Require(expected==result[k++] with{Offset=0});
            }
            foreach(var c in added){
                var note=c.After!;
                Require(result[k++] with{Offset=0}==new RawNote(0,1,0,0,0,0,0,(byte)note.Width,(byte)note.X,80,(uint)note.Tick,(uint)note.Axis,null));
            }
            return;
        }
        var left=prior.Image.Text!;var right=next.Image.Text!;
        var original=left.Rows;var rows=right.Rows;
        Require(left.HasBom==right.HasBom && original.Count+delta==rows.Count);
        int insert=original.Count;
        while(insert>0 && original[insert-1].Note==null)insert--;
        string newline=original.First(r=>r.Ending!="").Ending;
        int ordinal=0,j=0;
        static string N(long n)=>n.ToString(CultureInfo.InvariantCulture);
        for(int i=0;i<original.Count;i++){
            if(i==insert)j+=added.Length;
            var x=original[i];
            Change? change=null;
            if(x.Note!=null)changes.TryGetValue(ordinal++,out change);
            if(change is {After:null})continue;
            var y=rows[j++];
            string ending=x.Ending;
            if(added.Length>0 && i==insert-1 && ending=="")ending=newline;
            Require(y.Ending==ending);
            if(change?.After is {} note){
                var fields=x.Fields.ToArray();var n=x.Note!;
                if(n.Tick!=note.Tick)fields[4]=N(note.Tick);
                if(n.X!=note.X)fields[5]=N(note.X);
                if(n.Width!=note.Width)fields[6]=N(note.Width);
                if(n.Timeline!=note.Axis)fields[8]=N(note.Axis);
                Require(fields.SequenceEqual(y.Fields));
            }else if(title!=null && x.Section==Section.Meta && x.Fields[0]=="TITLE"){
                var fields=x.Fields.ToArray();fields[1]=title;Require(fields.SequenceEqual(y.Fields));
            }else{
                Require(x.Fields.Count==y.Fields.Count);
                for(int k=0;k<x.Fields.Count;k++)Require(x.Fields[k]==y.Fields[k]);
            }
        }
        for(int i=0;i<added.Length;i++){
            var row=rows[insert+i];var note=added[i].After!;
            var end=original[insert-1].Ending;
            if(end.Length==0 && i<added.Length-1)end=newline;
            Require(row.Ending==end && row.Fields.SequenceEqual(
                new[]{"t","N","N","N",N(note.Tick),N(note.X),N(note.Width),"8",N(note.Axis),"0"}));
        }
    }
}
