using ShortLab.Core.Binary;
using ShortLab.Core.Text;
namespace ShortLab.Core.Editing;

// A restricted input check for the lab fixtures. No operations on long objects.
internal static class ProtectedChains
{
    static ChartEditException Invalid(int index) =>
        new("CHAIN",$"unverified long-object structure at {index}");

    internal static void RequireClosed(IReadOnlyList<RawNote> notes){
        for(int i=0;i<notes.Count;i++){
            byte kind=notes[i].Kind;
            // SLIDE (6) is already verified by MgxcLayout.ValidateBindings.
            if(kind is not (5 or 9 or 10))continue;
            int start=i;
            if(notes[i].Phase!=1)throw Invalid(i);
            i++;
            while(i<notes.Count && notes[i].Kind==kind && notes[i].Phase is 2 or 3 or 4)i++;
            if(i==notes.Count || notes[i].Kind!=kind || notes[i].Phase!=5)throw Invalid(start);
        }
    }

    internal static void RequireClosed(IReadOnlyList<Row> rows){
        // An AIR or another chain may hang from a node at a deeper indentation.
        // Connect continuations to their actual parent rather than the preceding row.
        var open=new Dictionary<int,string>();
        foreach(var row in rows){
            if(row.Note is not { } n || n.Kind is not ("h" or "s" or "S" or "C"))continue;
            if(n.LongAttr=="BG"){
                open.Add(row.Number,n.Kind);
                continue;
            }
            if(n.ParentLine is not int root || !open.TryGetValue(root,out var kind) ||
               n.Kind!=kind || n.LongAttr is not ("ST" or "LC" or "EN"))
                throw Invalid(row.Number);
            if(n.LongAttr=="EN")open.Remove(root);
        }
        if(open.Count!=0)throw Invalid(open.Keys.First());
    }
}
