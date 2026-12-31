namespace AStudio;

// Start order is also the paint and pick order. Index the maximum end of
// small blocks, so an old, still-held note cannot force a sweep of every
// intervening short note. Queries reuse the caller's scratch list.
internal sealed class TimelineIndex815<T>(Func<T,double> first,Func<T,double> last)
{
    const int Block=16;
    T[] items=[];
    double[] end=[];
    int leaves;

    internal void Reset(T[] ordered){
        items=ordered;
        if(items.Length==0){leaves=0;end=[];return;}
        int n=1;
        while(n*Block<items.Length)n<<=1;
        leaves=n;
        if(end.Length!=2*n)end=new double[2*n];
        Array.Fill(end,double.NegativeInfinity);
        for(int i=0;i<items.Length;i++){
            int slot=n+i/Block;
            end[slot]=Math.Max(end[slot],last(items[i]));
        }
        for(int j=n-1;j>=1;j--)end[j]=Math.Max(end[2*j],end[2*j+1]);
    }
    internal void Collect(double from,double to,List<T> output)=>CollectSome(from,to,output,int.MaxValue);
    internal void CollectSome(double from,double to,List<T> output,int limit){
        output.Clear();
        if(leaves!=0&&from<=to)Visit(1,0,leaves*Block,from,to,output,limit);
    }
    void Visit(int node,int low,int high,double from,double to,List<T> output,int limit){
        if(output.Count>=limit||low>=items.Length||end[node]<from||first(items[low])>to)return;
        if(node>=leaves){
            int length=Math.Min(high,items.Length);
            for(int i=low;i<length;i++){
                var item=items[i];
                if(first(item)>to)break;
                if(last(item)>=from){output.Add(item);if(output.Count>=limit)return;}
            }
            return;
        }
        int mid=low+(high-low)/2;
        Visit(2*node,low,mid,from,to,output,limit);
        Visit(2*node+1,mid,high,from,to,output,limit);
    }
}

internal sealed partial class PerspectiveData {
    internal readonly TimelineIndex815<InkPath> PathTimes815=new(static v=>v.First,static v=>v.Last);
}

internal sealed partial class PreviewSurface {
    readonly List<InkPath> onStage815=[];
    void PickPaths815(PerspectiveData data,SightPlane p){
        if(WidthPath110==null){
            data.PathTimes815.Collect(p.PaintStart,p.Far,onStage815);
            return;
        }
        // A pending coordinate can move the edited path across either
        // boundary. Substitute it in its old z-order until commit.
        onStage815.Clear();
        foreach(var item in data.Paths){
            var v=Display110(item);
            if(v.First<=p.Far&&v.Last>=p.PaintStart)onStage815.Add(v);
        }
    }
}
