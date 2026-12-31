namespace AStudio;

// Drawing only needs membership. Keep pick order separately so removing the
// active segment also restores the previous active segment across paths.
internal sealed class PartSetR5 {
    readonly Dictionary<Guid,Dictionary<int,LinkedListNode<(Guid Id,int Start)>>> paths=[];
    readonly LinkedList<(Guid Id,int Start)> order=new();
    internal int Count=>order.Count;
    internal Guid[] Ids=>[..paths.Keys];
    internal (Guid Id,int Start)? Active=>order.Last?.Value;
    internal bool Has(Guid id,int part)=>part>=0&&paths.TryGetValue(id,out var set)&&set.ContainsKey(part);
    internal bool Touches(Guid id,int node)=>node>=0&&paths.TryGetValue(id,out var set)&&
        (set.ContainsKey(node)||set.ContainsKey(node-1));
    internal int[] Picks(Guid id)=>paths.TryGetValue(id,out var set)?[..set.Keys.Order()]:[];
    internal int First(Guid id)=>Active is {} a&&a.Id==id?a.Start:
        paths.TryGetValue(id,out var set)?set.Keys.First():-1;
    internal void Clear(){paths.Clear();order.Clear();}
    internal void Remove(Guid id){
        if(paths.Remove(id,out var set))foreach(var n in set.Values)order.Remove(n);
    }
    internal void Toggle(Guid id,int part){
        ArgumentOutOfRangeException.ThrowIfNegative(part);
        if(!paths.TryGetValue(id,out var set))paths[id]=set=[];
        if(set.Remove(part,out var n)){
            order.Remove(n);
            if(set.Count==0)paths.Remove(id);
        }else set[part]=order.AddLast((id,part));
    }
    internal void SetOnly(Guid id,int part)=>SetRange(id,part,part);
    internal void SetRange(Guid id,int a,int b){
        ArgumentOutOfRangeException.ThrowIfNegative(a);
        ArgumentOutOfRangeException.ThrowIfNegative(b);
        Clear();
        for(int i=a;;i+=a<b?1:-1){
            Toggle(id,i);
            if(i==b)break;
        }
    }
}
