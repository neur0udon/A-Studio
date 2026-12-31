using Avalonia;
using System;
using System.Collections.Generic;
using System.Linq;
namespace AStudio;

// A node controls geometry. Action ticks are independent judgements. Only
// allocate arrays on commit, or while the local editor is open, never on play.
internal static class SkyChange109 {
    internal const int BatchLimit=1024;

    internal static long[] Hits(InkPath v)=>v.Actions??[];
    internal static InkPath Explicit(InkPath v)=>v.Pen=="line"&&v.Actions==null?v with{Actions=Hits(v)}:v;
    internal static int LowerBound(PenNode[] nodes,long time){
        int a=0,b=nodes.Length;
        while(a<b){int m=(a+b)>>1;if(nodes[m].Tick<time)a=m+1;else b=m;}
        return a;
    }
    internal static InkPath Toggle(InkPath v,long tick){
        if(v.Pen is not ("line" or "airhold")||tick<=v.First||tick>v.Last)throw new InvalidOperationException("Action 需要放在起点之后。");
        var was=Hits(v);
        int pos=Array.BinarySearch(was,tick);
        return v.WithHits81(pos>=0?[..was[..pos],..was[(pos+1)..]]:[..was[..~pos],tick,..was[~pos..]]);
    }
    internal static bool CanDrop(InkPath v,int i){
        if((uint)i>=v.Nodes.Length)return false;
        if(v.Pen=="crush")return v.Nodes.Length>1;
        if(v.Pen!="line"||v.Nodes.Length<=2)return false;
        // Never discard a judgement by trimming the line under it.
        if(i!=0&&i!=v.Nodes.Length-1)return true;
        var ticks=Hits(v);
        return ticks.Length==0||(i==0?ticks[0]>v.Nodes[1].Tick:ticks[^1]<=v.Nodes[^2].Tick);
    }
    internal static InkPath Drop(InkPath v,int i){
        if(!CanDrop(v,i))throw new InvalidOperationException("保留必要端点和所有 Action 后才能移除此点。");
        v=Explicit(v);
        PenNode[] nodes=[..v.Nodes[..i],..v.Nodes[(i+1)..]];
        if(i==0)nodes[0]=nodes[0] with{Curve=0};
        return v with{Nodes=nodes};
    }
    internal static InkPath Bend(InkPath v,int end,int kind){
        if(!CornerR5.Spatial(v.Pen)||end<=0||end>=v.Nodes.Length||!PenCurve.Valid813(v.Pen,kind))
            throw new InvalidOperationException("请选择空中线上的一段。");
        if(PenCurve.Kind(v.Pen,v.Nodes[end])==kind)return v;
        var nodes=(PenNode[])v.Nodes.Clone();
        nodes[end]=PenCurve.Bend(v.Pen,nodes[end],kind);
        return v with{Nodes=nodes};
    }
    // A Hold needs a real footprint. Only offer the conversion when an
    // integral 1..16-lane key can keep the centre exactly where it was.
    internal static bool CanHold(InkPath v)=>v.Pen=="line"&&v.Nodes.Length==2&&v.First<v.Last&&
        v.Nodes[0].AxisX==v.Nodes[1].AxisX&&v.Nodes.All(n=>n.HeightZ==8&&
            n.AxisX>=.5&&n.AxisX<=15.5);
    internal static InkPath Switch(InkPath v,int preferredWidth=4){
        if(v.Pen=="airhold")return v with{Pen="line",Actions=Hits(v),
            ActionWidths81=Hits(v).Length>0?Enumerable.Repeat(v.Nodes[0].Width,Hits(v).Length).ToArray():null,
            Nodes=v.Nodes.Select(n=>PenNode.Line(n.Tick,n.AxisX)).ToArray()};
        if(!CanHold(v))throw new InvalidOperationException("需要两个同 X、同为 Z8 且能放置 Hold 的节点。");
        double x=v.Nodes[0].AxisX;
        int max=(int)(2*Math.Min(x,16-x));
        int w=Math.Min(preferredWidth,max);
        if(2*x==Math.Round(2*x)&&(2*x-w)%2!=0)w=w>1?w-1:w+1;
        return v with{Pen="airhold",Actions=Hits(v),ActionWidths81=null,
            Nodes=v.Nodes.Select(n=>new PenNode(n.Tick,0,w).WithLaneR6(x-w*.5,w)).ToArray()};
    }
    internal static bool Between(InkPath v,int i,long tick)=>
        v.Pen is "line" or "crush"&&i>0&&i<v.Nodes.Length&&v.Nodes[i-1].Tick<tick&&tick<v.Nodes[i].Tick;
    internal static PenNode Middle(InkPath v,int i,long time){
        if(!Between(v,i,time))throw new InvalidOperationException("请在两个节点之间选择一个空拍。");
        var a=v.Nodes[i-1];var b=v.Nodes[i];
        var (t,h)=PenCurve.OnPath813(a,b,PenCurve.Kind(v.Pen,b),(time-a.Tick)/(double)(b.Tick-a.Tick));
        double x=a.AxisX+(b.AxisX-a.AxisX)*t,z=a.HeightZ+(b.HeightZ-a.HeightZ)*h;
        if(v.Pen=="line")return PenNode.Line(time,x,Math.Round(z,6),PenCurve.AirKind(b));
        int width=Math.Clamp((int)Math.Floor(a.Width+(b.Width-a.Width)*t+.5),1,16);
        int left=Math.Clamp((int)Math.Floor(x-width*.5+.5),0,16-width);
        var node=new PenNode(time,left,width){Curve=b.Curve};
        if(a.CenterX!=null||b.CenterX!=null||Math.Abs(x-node.AxisX)>1e-7)node=node.AtCenter(x,width);
        return node with{Z=z==8?null:Math.Round(z,6)};
    }
    internal static InkPath Insert(InkPath v,int i,PenNode n){
        if(!Between(v,i,n.Tick))throw new InvalidOperationException("节点时刻已改变，请重新选择。");
        v=Explicit(v);
        var next=PenCurve.Bend(v.Pen,n,PenCurve.Kind(v.Pen,v.Nodes[i]));
        if(v.Pen=="crush"&&v.Nodes[i-1].Guide&&v.Nodes[i].Guide)next=next with{Guide=true};
        return v with{Nodes=[..v.Nodes[..i],next,..v.Nodes[i..]]};
    }
    // The active meter decides the absolute beat origins. The head is not
    // a judgement, and the tail is offered only when it falls on a grid mark.
    internal static long[] Fill(InkPath v,PerspectiveData data,int divisions,long start,long end){
        if(v.Pen is not ("line" or "airhold")||start<v.First||start>=end||end>v.Last||divisions<=0)
            throw new InvalidOperationException("请选择有效的 Air 区间和节拍密度。");
        var existing=Hits(v);
        long span=end-start;
        int parts=Math.Min(divisions,GridDensity.EveryTick);
        const string tooMany="超过 1024 个新判定，请调低密度。";
        if(span>(BatchLimit+1L+existing.Length)*((1920+parts-1)/parts+1L))
            throw new InvalidOperationException(tooMany);
        var add=new List<long>();long last=start;
        foreach(var mark in data.Grid.Lines(start,end,span*4d,parts)){
            if(mark.Tick<=last||mark.Tick>end)continue;
            last=mark.Tick;
            if(Array.BinarySearch(existing,last)>=0)continue;
            if(add.Count==BatchLimit)throw new InvalidOperationException(tooMany);
            add.Add(last);
        }
        return add.ToArray();
    }
}
