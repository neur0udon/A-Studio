using M11;

namespace AStudio;
internal sealed partial class PerspectiveData
{
    // Auxiliary vertices only shape the ribbon. Its head colour fades until the
    // first scored bend (or the end), regardless of how finely it was sampled.
    internal readonly Dictionary<InkPath,long> KeyedRamps815=new(ReferenceEqualityComparer.Instance);
    internal readonly Dictionary<SpanNote,(double Start,double End)> NativeRamps815=new(ReferenceEqualityComparer.Instance);

    void IndexSlide815(InkPath path){
        var nodes=path.Nodes;
        if(path.Pen!="slide"||path.SharedHead813||nodes.Length<3||nodes[0].Guide||!nodes[1].Guide)return;
        int i=2;
        while(i<nodes.Length-1&&nodes[i].Guide)i++;
        KeyedRamps815[path]=nodes[i].Tick;
    }

    void IndexSlides815(Chart chart){
        if(!chart.Spans.Any(s=>s.Start.Kind==Kind.Slide&&s.Start.Role=="BG"&&s.End.Role=="LC"))return;
        foreach(var chain in ComboIndex.Chains(chart)){
            if(chain.Count<2||chain[0].Start.Kind!=Kind.Slide||chain[0].End.Role!="LC")continue;
            int last=1;
            while(last<chain.Count-1&&chain[last].End.Role=="LC")last++;
            var range=((double)chain[0].Start.Tick,(double)chain[last].End.Tick);
            for(int i=0;i<=last;i++)NativeRamps815[chain[i]]=range;
        }
    }
}
