#nullable enable
using ShortLab.Core.Editing;

// Private in-memory review only. No product registration, destination or SaveCopy API.
internal sealed partial class ReviewedSession(byte[] source,bool working=false)
{
    readonly object gate = new();
    ShortSession current = new(source,working);
    Ref[] selection = [];
    public Captured Capture(){ lock(gate) return current.Capture(); }
    public int SelectionCount { get { lock(gate) return selection.Length; } }

    Captured Require(RevisionKey key)
    {
        var now = current.Capture();
        if (now.Key!=key) throw new ChartEditException("STALE","Review needs a fresh revision");
        return now;
    }
    static void Bind(Captured view,Ref item)
    {
        if ((uint)item.Index>=(uint)view.Notes.Length || view.Notes[item.Index]!=item)
            throw new ChartEditException("TARGET","Re-select the eligible note");
    }
    internal void Select(RevisionKey key,params Ref[] items)
    {
        lock(gate){
            var view=Require(key);
            var copy=items.ToArray();
            foreach(var item in copy) Bind(view,item);
            selection=copy;
        }
    }
    internal void Apply(RevisionKey key,params Op[] operations)
    {
        lock(gate){
            var view=Require(key);
            var plan=operations.ToArray();
            foreach(var op in plan){
                if(op is null) throw new ChartEditException("EMPTY","No operation");
                if(op.Target is Ref t) Bind(view,t);
                var before=op.Target?.Short;
                var after=op.After;
                if(before?.Kind==Variant.Flick){
                    // The studio can retime and resize N without converting its type or creating N.
                    if(after!=null && (after.Kind!=Variant.Flick ||
                       (!working&&(after.Tick!=before.Tick||after.Width!=before.Width)) || after==before))
                        throw new ChartEditException("N_EXISTING","FLICK N 不能改向");
                }
                else if(after?.Kind==Variant.Flick)
                    throw new ChartEditException("N_CREATE","No insertion or conversion to N");
            }
            current.ApplyAt(key,plan);
            selection=[];
        }
    }
    internal void Undo(RevisionKey key){lock(gate){current.UndoAt(key);selection=[];}}
    internal void Redo(RevisionKey key){lock(gate){current.RedoAt(key);selection=[];}}
    internal void Reload(byte[] bytes){lock(gate){current=new ShortSession(bytes,working);selection=[];}}
}
