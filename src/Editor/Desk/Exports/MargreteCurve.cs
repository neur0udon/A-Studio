namespace AStudio;

// Only the exchange copy is polygonal. Never insert these vertices into
// InkPath or feed them back into the judge/interval calculation.
internal static class MargreteCurve {
    internal readonly record struct Vertex(PenNode Node,bool Hit);
    internal sealed class Measure {
        internal int Segments,Controls,RoundedActions,Limited813;
        internal double X,Z;
        internal void Include(double x,double z){
            X=Math.Max(X,x);Z=Math.Max(Z,z);
        }
    }

    // In native units A,B are either the two integer edges or the same
    // half-lane AIR centre. H is measured in tenths. Time stays in ticks.
    readonly record struct Sample(long Tick,double A,double B,double H) {
        internal Sample Snap(InkPath? rail){
            int a=Round(A),b=Round(B);
            // In half-lane units a tie is a quarter lane in the editor.
            // Pick the same side relative to the chart centre after mirroring.
            // An explicit Action width chooses the legal parity in a tie.
            if(rail!=null&&Math.Abs(A-Math.Floor(A)-.5)<=1e-10){
                int w=rail.ExactActionWidth(Tick);
                if(w==0?A>16:(a&1)!=(w&1))a--;
                b=a;
            }
            return new(Tick,a,b,Round(H));
        }
        static int Round(double value)=>(int)Math.Floor(value+0.5000000001);
    }
    readonly struct Segment {
        readonly Sample p,q;
        readonly InkPath? rail;
        readonly int xMode,zMode;
        readonly bool axis,spatial,hidden;
        readonly double scale;
        readonly CurveBounds813 bounds;
        readonly double[]? cuts;
        internal readonly bool Limited813;
        internal readonly bool Curved;
        internal Segment(int kind,int shape,PenNode from,PenNode to,InkPath owner,bool prepare=false){
            rail=kind==9?owner:null;
            axis=kind==9;spatial=kind is 9 or 10;hidden=to.HideLineR8;
            scale=axis?.5:1;
            p=Read(from,axis,spatial);q=Read(to,axis,spatial);
            xMode=shape switch{1 or 4 or 5=>1,2 or 6 or 7=>2,3=>3,>=8=>shape,_=>0};
            zMode=shape switch{4 or 6=>2,5 or 7=>1,3=>3,>=8=>shape,_=>0};
            bounds=PenCurve.CanOvershoot813(shape)?CurveBounds813.For(from,to):CurveBounds813.Free;
            cuts=prepare&&shape>=8?CurveError.Cuts813(shape-4,bounds,out Limited813):null;
            Curved=q.Tick>p.Tick&&((xMode!=0&&(p.A!=q.A||p.B!=q.B))||(zMode!=0&&p.H!=q.H));
        }
        static Sample Read(PenNode n,bool axis,bool sky)=>axis
            ?new(n.Tick,2*n.AxisX,2*n.AxisX,Math.Round(10*n.HeightZ))
            :new(n.Tick,n.LaneX,n.LaneX+n.Width,sky?Math.Round(10*n.HeightZ):80);
        double Progress(long t)=>(t-p.Tick)/(double)(q.Tick-p.Tick);
        internal Sample Value(long t){
            if(t==p.Tick)return p;
            if(t==q.Tick)return q;
            double u=Progress(t),x=bounds.Limit(PenCurve.Weight(xMode,u)),z=xMode==zMode?x:PenCurve.Weight(zMode,u);
            return new(t,p.A+(q.A-p.A)*x,p.B+(q.B-p.B)*x,p.H+(q.H-p.H)*z);
        }
        internal PenNode Node(Sample s){
            if(axis)return PenNode.Line(s.Tick,s.A*.5,s.H/10);
            return new PenNode(s.Tick,(int)s.A,(int)(s.B-s.A)){
                Guide=true,HideLineR8=hidden,Z=spatial&&s.H!=80?s.H/10:null
            };
        }

        // As in Air Curve Converter, invert the easing where the curve
        // crosses a grid line. A single joint timeline also covers changing
        // widths and mixed X/Z easing. Never round authored timing to a grid.
        internal List<long> Crossings(){
            var times=new List<long>();
            if(cuts!=null)foreach(double t in cuts)AddTick(times,t);
            Cross(times,(int)Math.Abs(q.A-p.A),xMode);
            if(Math.Abs(q.B-p.B)!=Math.Abs(q.A-p.A))Cross(times,(int)Math.Abs(q.B-p.B),xMode);
            if(spatial)Cross(times,(int)Math.Abs(q.H-p.H),zMode);
            times.Sort();
            return times;
        }
        void AddTick(List<long> output,double u){
            long tick=p.Tick+(long)Math.Round(u*(q.Tick-p.Tick),MidpointRounding.AwayFromZero);
            if(p.Tick<tick&&tick<q.Tick)output.Add(tick);
        }
        void Cross(List<long> output,int steps,int mode){
            if(steps==0)return;
            if(cuts!=null){
                // Include every passage across a grid line, including successive
                // reversals and excursions outside the authored endpoint range.
                int id=mode-4;
                for(int j=1;j<cuts.Length;j++){
                    double a=cuts[j-1],b=cuts[j];
                    if(Math.BitIncrement(a)>=b)continue;
                    double x=bounds.Limit(RpeEase813.Value(id,a)),y=bounds.Limit(RpeEase813.Value(id,b));
                    int first=(int)Math.Floor(Math.Min(x,y)*steps)+1;
                    int stop=(int)Math.Ceiling(Math.Max(x,y)*steps);
                    for(int k=first;k<stop;k++)
                        AddTick(output,CurveError.Inverse813(id,a,b,k/(double)steps));
                }
                return;
            }
            for(int i=1;i<steps;i++){
                double f=i/(double)steps;
                double inverse=mode switch{
                    1=>Math.Asin(f)*(2/Math.PI),
                    2=>Math.Acos(1-f)*(2/Math.PI),
                    3=>.5-Math.Sin(Math.Asin(1-2*f)/3),
                    _=>f
                };
                AddTick(output,inverse);
            }
        }
        double Error(int mode,double start,double finish,double from,double a,double to,double b)=>
            cuts==null?CurveError.Max(mode,start,finish-start,from,a,to,b):
            CurveError.Max813(mode-4,start,finish-start,from,a,to,b,bounds,cuts);
        (double X,double Z) Deviation(Sample a,Sample b){
            double from=Progress(a.Tick),to=Progress(b.Tick);
            double dx=Error(xMode,p.A,q.A,from,a.A,to,b.A);
            if(!axis&&p.B-p.A!=q.B-q.A)
                dx=Math.Max(dx,Error(xMode,p.B,q.B,from,a.B,to,b.B));
            double dz=p.H==q.H?0:Error(zMode,p.H,q.H,from,a.H,to,b.H);
            return (dx*scale,dz/10);
        }
        internal void Fit(long lo,long hi,List<long>? times,ref int next,List<Vertex> output,Measure stats){
            if(hi<=lo)return;
            Sample a=Value(lo).Snap(rail),b=Value(hi).Snap(rail);
            if(times==null||next>=times.Count||times[next]>=hi){
                var d=Deviation(a,b);stats.Include(d.X,d.Z);return;
            }
            // Rebounds can cross a native lane more than once. Keep per-frame
            // stack use bounded, including paths with many Action intervals.
            int size=times.Count-next+2;
            Span<Sample> candidates=size<=128?stackalloc Sample[size]:new Sample[size];
            int count=1;
            candidates[0]=a;
            while(next<times.Count&&times[next]<hi){
                long t=times[next++];
                if(t>candidates[count-1].Tick)candidates[count++]=Value(t).Snap(rail);
            }
            candidates[count++]=b;
            // Choose the path with low continuous geometric error. An edge
            // cost keeps redundant points off the native grid. A midpoint
            // check alone would miss a symmetric B curve completely.
            Span<double> cost=count<=128?stackalloc double[count]:new double[count];
            Span<int> prior=count<=128?stackalloc int[count]:new int[count];
            cost[0]=0;
            const double pointCost=.012*.012;
            for(int j=1;j<count;j++){
                double best=double.PositiveInfinity;
                int via=0;
                for(int i=0;i<j;i++){
                    double fixedCost=cost[i]+(i==0?0:pointCost);
                    if(fixedCost>=best)continue;
                    var left=candidates[i];var right=candidates[j];
                    double span=(right.Tick-left.Tick)/(double)(hi-lo);
                    if(cuts!=null&&i+1<j){
                        // An already sampled midpoint gives a cheap lower bound.
                        var sample=candidates[(i+j)/2];
                        var mid=Value(sample.Tick);
                        double f=(mid.Tick-left.Tick)/(double)(right.Tick-left.Tick);
                        double dx=Math.Abs(mid.A-left.A-(right.A-left.A)*f)*scale;
                        double dz=(mid.H-left.H-(right.H-left.H)*f)/10;
                        if(fixedCost+span*(dx*dx+dz*dz)>=best)continue;
                    }
                    var d=Deviation(left,right);
                    double value=fixedCost+span*(d.X*d.X+d.Z*d.Z);
                    if(value<best){via=i;best=value;}
                }
                cost[j]=best;prior[j]=via;
            }
            int begin=output.Count;
            for(int j=count-1;j>0;j=prior[j]){
                int i=prior[j];
                var d=Deviation(candidates[i],candidates[j]);
                stats.Include(d.X,d.Z);
                if(i==0)break;
                output.Add(new(Node(candidates[i]),false));stats.Controls++;
            }
            output.Reverse(begin,output.Count-begin);
        }
    }

    static bool Representable(PenNode n,int kind){
        if(kind==9)return MargreteGrid.TryCentre(n.AxisX,0,out _,out _)&&MargreteGrid.TryHeight(n.HeightZ,out _);
        return MargreteGrid.TrySpan(n.LaneX,n.Width,out _)&&(kind!=10||MargreteGrid.TryHeight(n.HeightZ,out _));
    }
    // Compute only the selected hit, without flattening a whole path on every
    // frame. Imported endpoints and legacy off-grid data retain their values.
    internal static PenNode HitPoint813(InkPath path,long tick){
        var nodes=path.Nodes;
        int i=CornerR5.End(nodes,tick);
        var b=nodes[i];
        if(b.Tick==tick||path.Pen=="airhold")return b with{Tick=tick};
        var a=nodes[i-1];
        if(a.Tick==tick)return a;
        if(Representable(a,9)&&Representable(b,9)){
            var segment=new Segment(9,PenCurve.Kind(path.Pen,b),a,b,path);
            return segment.Node(segment.Value(tick).Snap(path));
        }
        return SkyChange109.Middle(path,i,tick);
    }
    internal static List<Vertex> Expand(InkPath path,int kind,Measure stats){
        long[] hits=SkyChange109.Hits(path);
        var points=new List<Vertex>(path.Nodes.Length+hits.Length);
        int j=0;
        for(int i=0;i<path.Nodes.Length;i++){
            var n=path.Nodes[i];
            if(i>0){
                var prev=path.Nodes[i-1];
                int shape=PenCurve.Kind(path.Pen,n);
                bool extra=j<hits.Length&&hits[j]<n.Tick;
                if(prev.Tick<n.Tick&&(shape!=0||extra)){
                    bool valid=kind is 6 or 9 or 10&&Representable(prev,kind)&&Representable(n,kind);
                    var segment=new Segment(kind,shape,prev,n,path,valid);
                    bool curved=valid&&segment.Curved;
                    if(curved)stats.Segments++;
                    if(curved&&segment.Limited813)stats.Limited813++;
                    var times=curved?segment.Crossings():null;
                    long lo=prev.Tick;
                    int next=0;
                    while(j<hits.Length&&hits[j]<n.Tick){
                        long t=hits[j++];
                        if(!valid){
                            points.Add(new(kind==8?n with{Tick=t}:SkyChange109.Middle(path,i,t),true));
                        }else{
                            segment.Fit(lo,t,times,ref next,points,stats);
                            var ideal=segment.Value(t);
                            var snap=ideal.Snap(kind==9?path:null);
                            if(Math.Abs(ideal.A-snap.A)>1e-8||Math.Abs(ideal.H-snap.H)>1e-8)stats.RoundedActions++;
                            points.Add(new(segment.Node(snap),true));
                        }
                        lo=t;
                    }
                    if(curved||valid&&extra)segment.Fit(lo,n.Tick,times,ref next,points,stats);
                }
            }
            bool hit=j<hits.Length&&hits[j]==n.Tick&&CornerR5.LastAt(path.Nodes,i);
            if(hit)j++;
            points.Add(new(n,hit));
            if(points.Count>1_000_000)throw new InvalidDataException("切分后超出 MGXC 的记录上限。");
        }
        if(j!=hits.Length)throw new InvalidDataException("存在无法落到线段上的 Action。");
        return points;
    }
}
