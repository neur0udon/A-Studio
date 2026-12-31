using System;
using System.Collections.Generic;

namespace AStudio;

// Indices here are RPE easingType values, independent of the editor's pen codes.
internal static class RpeEase813 {
    static readonly string[] Names=[
        "Linear","Out Sine","In Sine","Out Quad","In Quad","In Out Sine","In Out Quad",
        "Out Cubic","In Cubic","Out Quart","In Quart","In Out Cubic","In Out Quart",
        "Out Quint","In Quint","Out Expo","In Expo","Out Circ","In Circ","Out Back","In Back",
        "In Out Circ","In Out Back","Out Elastic","In Elastic","Out Bounce","In Bounce",
        "In Out Bounce","In Out Elastic"
    ];
    internal static string Name(int id)=>Names[id is >=1 and <=29?id-1:0];

    const double HalfPi=Math.PI/2,Back=1.70158,PairedBack=2.5949095;
    const double Frequency=20*Math.PI/3,PairedFrequency=40*Math.PI/9;
    static readonly double Decay=10*Math.Log(2);

    // Expo and Elastic explicitly pin their endpoints. Keep all interior overshoot.
    internal static double Value(int id,double t)=>t<=0?0:t>=1?1:Evaluate(id,t,false);
    internal static double Derivative(int id,double t)=>Evaluate(id,Math.Clamp(t,0,1),true);

    static double Evaluate(int id,double t,bool slope){
        switch(id){
            case 2:return slope?HalfPi*Math.Sin(HalfPi*(1-t)):Math.Sin(HalfPi*t);
            case 3:return slope?HalfPi*Math.Sin(HalfPi*t):1-Math.Cos(HalfPi*t);
            case 6:return slope?HalfPi*Math.Sin(Math.PI*Math.Min(t,1-t)):.5+.5*Math.Sin(Math.PI*(t-.5));
            case 16:case 17:
                double e=Math.Exp(-Decay*(id==16?t:1-t));
                return slope?Decay*e:id==16?1-e:e;
            case 18:
                // Factoring the radicand keeps the slope finite even one ULP from zero.
                double y=Math.Sqrt(t*(2-t));
                return slope?(1-t)/y:y;
            case 24:case 25:case 29:return Elastic(id,t,slope);
            case 26:case 27:case 28:return Bounce(id,t,slope);
        }

        // Reflect the In curve for Out, and scale both axes equally for In Out.
        // Both operations leave the first derivative at the mapped point unchanged.
        bool paired=id is 7 or 12 or 13 or 22 or 23;
        bool reflect=id is 4 or 8 or 10 or 14 or 20 || paired&&t>.5;
        double x=(reflect?1-t:t)*(paired?2:1),xx=x*x;
        double value;
        switch(id){
            case 4:case 5:case 7:value=slope?2*x:xx;break;
            case 8:case 9:case 12:value=slope?3*xx:xx*x;break;
            case 10:case 11:case 13:value=slope?4*xx*x:xx*xx;break;
            case 14:case 15:value=slope?5*xx*xx:xx*xx*x;break;
            case 19:case 22:
                double radius=Math.Sqrt((1-x)*(1+x));
                value=slope?x/radius:xx/(1+radius);
                break;
            case 20:case 21:case 23:
                double c=paired?PairedBack:Back;
                value=slope?x*(3*(1+c)*x-2*c):xx*((1+c)*x-c);
                break;
            default:return slope?1:t;
        }
        if(slope)return value;
        if(paired)value*=.5;
        return reflect?1-value:value;
    }

    static double Elastic(int id,double t,bool slope){
        bool paired=id==29,inward=id==25||paired&&t<.5;
        double x=paired?Math.Abs(2*t-1):inward?1-t:t;
        double w=paired?PairedFrequency:Frequency;
        double envelope=Math.Exp(-Decay*x),cos=Math.Cos(w*x);
        if(slope)return envelope*(Decay*cos+w*Math.Sin(w*x));
        double offset=envelope*cos*(paired?.5:1);
        return inward?offset:1-offset;
    }

    // The parabolas are symmetric about cuts 0, 2, 4 and 6 when counted from
    // their origin. Compare t directly with the stored knots. Transforming t
    // first can round both neighbours of an In Bounce corner to the same side.
    static double Bounce(int id,double t,bool slope){
        double[] cuts=Breaks(id);
        int origin=id==26?0:7,sign=id==27||id==28&&t<.5?-1:1;
        bool Before(int i)=>sign*t<sign*cuts[origin+sign*i];
        (int vertex,double floor)=Before(1)?(0,0d):Before(3)?(2,.75):Before(5)?(4,.9375):(6,.984375);
        // At a join, preserve the exact contact height even after rounding its time.
        if(!slope&&vertex!=0&&t==cuts[origin+sign*(vertex-1)])return sign>0?1:0;
        double scale=id==28?2:1;
        double x=(t-cuts[origin+sign*vertex])*sign*scale*2.75;
        return slope?5.5*x:cuts[origin]+sign*(floor+x*x)/scale;
    }

    // Each open interval is monotone in both value and slope. The returned
    // arrays are shared so callers can sample the common curves without allocations.
    static readonly double[][] Cuts=BuildCuts();
    internal static double[] Breaks(int id)=>Cuts[id is >=1 and <=29?id:1];
    static double[][] BuildCuts(){
        var cuts=new double[30][];
        Array.Fill(cuts,[0,1]);
        cuts[6]=cuts[7]=cuts[12]=cuts[13]=cuts[22]=[0,.5,1];
        // The nontrivial roots of Back'' and Back' are b and 2b respectively.
        double b=Back/(3*(1+Back)),p=PairedBack/(6*(1+PairedBack));
        cuts[20]=[0,1-2*b,1-b,1];
        cuts[21]=[0,b,2*b,1];
        cuts[23]=[0,p,2*p,.5,1-2*p,1-p,1];
        cuts[24]=ElasticCuts(24);
        cuts[25]=ElasticCuts(25);
        cuts[29]=ElasticCuts(29);
        // Express bounce times as exact multiples of 1/22 before the final
        // division, including the mirrored and half-duration variants.
        ReadOnlySpan<int> knots=[0,8,12,16,18,20,21,22];
        cuts[26]=new double[8];
        cuts[27]=new double[8];
        cuts[28]=new double[15];
        for(int i=0;i<knots.Length;i++){
            cuts[26][i]=knots[i]/22d;
            cuts[27][7-i]=(22-knots[i])/22d;
            cuts[28][7-i]=(22-knots[i])/44d;
            cuts[28][7+i]=(22+knots[i])/44d;
        }
        return cuts;
    }

    static double[] ElasticCuts(int id){
        double w=id==29?PairedFrequency:Frequency,phase=Math.Atan(Decay/w);
        var cuts=new List<double>{0,1};
        if(id==29)cuts.Add(.5);
        // In the single-sided variants the pinned endpoint reverses the
        // last tiny overshoot. Isolate its jump from the last smooth interval.
        else cuts.Add(id==24?Math.BitDecrement(1):Math.BitIncrement(0));
        // For 1-exp(-a*x)*cos(w*x), the first and second derivatives have
        // signs sin(w*x+phase) and cos(w*x+2*phase), phase = atan(a/w).
        AddRoots(Math.PI-phase);
        AddRoots(HalfPi-2*phase);
        cuts.Sort();
        return cuts.ToArray();

        void AddRoots(double first){
            for(int k=0;;k++){
                double x=(first+k*Math.PI)/w;
                if(x>=1)return;
                if(id==29){
                    cuts.Add((1-x)*.5);
                    cuts.Add((1+x)*.5);
                }else cuts.Add(id==24?x:1-x);
            }
        }
    }
}
