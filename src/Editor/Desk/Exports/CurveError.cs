namespace AStudio;

// The signed distance between an easing function and one chord can have
// extrema only at an endpoint or where their derivatives agree.
internal static class CurveError {
    // Invert one monotone piece, never the entire bouncing curve.
    internal static double Inverse813(int id,double a,double b,double target){
        bool rising=RpeEase813.Value(id,a)<RpeEase813.Value(id,b);
        for(int i=0;i<46;i++){
            double m=(a+b)*.5;
            if((RpeEase813.Value(id,m)<target)==rising)a=m;else b=m;
        }
        return (a+b)*.5;
    }
    internal static double[] Cuts813(int id,CurveBounds813 bounds,out bool clipped){
        var cuts=RpeEase813.Breaks(id);
        List<double>? result=null;
        clipped=false;
        for(int j=1;j<cuts.Length;j++){
            double a=cuts[j-1],b=cuts[j];
            double va=RpeEase813.Value(id,a),vb=RpeEase813.Value(id,b);
            double low=Math.Min(va,vb),high=Math.Max(va,vb);
            if(low<bounds.Low-1e-12||high>bounds.High+1e-12)clipped=true;
            if(Math.BitIncrement(a)>=b)continue;
            if(low<bounds.Low&&bounds.Low<high)
                (result??=new(cuts)).Add(Inverse813(id,a,b,bounds.Low));
            if(low<bounds.High&&bounds.High<high)
                (result??=new(cuts)).Add(Inverse813(id,a,b,bounds.High));
        }
        if(result==null)return cuts;
        result.Sort();
        return result.ToArray();
    }
    // Every open piece has monotone slope or is flat at a physical limit.
    // Check one-sided endpoint values too. RPE Expo/Elastic pin their ends.
    internal static double Max813(int id,double origin,double delta,double from,double start,double to,double end,
        CurveBounds813 bounds,double[] cuts){
        double chord=(end-start)/(to-from);
        double At(double t)=>Math.Abs(origin+delta*bounds.Limit(RpeEase813.Value(id,t))-(start+chord*(t-from)));
        double worst=Math.Max(At(from),At(to));
        if(delta==0)return worst;
        double slope=chord/delta;
        for(int j=1;j<cuts.Length&&cuts[j-1]<to;j++){
            double a=Math.Max(from,cuts[j-1]),b=Math.Min(to,cuts[j]);
            if(a>=b)continue;
            worst=Math.Max(worst,Math.Max(At(a),At(b)));
            a=Math.BitIncrement(a);b=Math.BitDecrement(b);
            if(a>b)continue;
            worst=Math.Max(worst,Math.Max(At(a),At(b)));
            double va=RpeEase813.Derivative(id,a)-slope,vb=RpeEase813.Derivative(id,b)-slope;
            if((va<0)==(vb<0))continue;
            for(int k=0;k<31;k++){
                double m=(a+b)*.5;
                if((RpeEase813.Derivative(id,m)<slope)==(va<0))a=m;else b=m;
            }
            worst=Math.Max(worst,At((a+b)*.5));
        }
        return worst;
    }
    internal static double Max(int shape,double origin,double delta,double from,double start,double to,double end){
        double At(double u)=>Math.Abs(origin+delta*PenCurve.Weight(shape,u)-
            (start+(end-start)*((u-from)/(to-from))));
        double worst=Math.Max(At(from),At(to));
        if(shape==0||delta==0)return worst;
        double slope=(end-start)/delta/(to-from);
        if(slope<=0)return worst;
        void Test(double u){
            if(u>from&&u<to)worst=Math.Max(worst,At(u));
        }
        if(shape==3){
            if(slope<1.5){
                double high=.5+Math.Sqrt(.25-slope/6);
                Test(high);Test(slope/(6*high));
            }
        }else if(slope<Math.PI/2){
            double phi=Math.Asin(slope*(2/Math.PI))*(2/Math.PI);
            Test(shape==1?1-phi:phi);
        }
        return worst;
    }
}
