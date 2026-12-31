using Avalonia;
using System.Diagnostics;

namespace AStudio;

internal sealed partial class PreviewSurface
{
    // The last tick of the counter is independent of the sound cursor, the
    // editor selection and the response time of the output device.
    ComboIndex? previousCounter;
    int previousCombo;
    long lastComboPulse=-1;
    double comboPosition;
    internal readonly record struct ComboPose(double Space,double Width,double Height,double Rise) {
        internal static readonly ComboPose Rest=new(1,1,1,0);
    }
    internal ComboPose DigitPose {get;private set;}=ComboPose.Rest;

    internal void ResetComboMotion(){
        previousCounter=null;
        lastComboPulse=-1;
        DigitPose=ComboPose.Rest;
    }
    internal void StepComboMotion(ComboIndex counter,double tick,long stamp){
        int value=counter.At(tick);
        if(!ReferenceEquals(previousCounter,counter)||tick<comboPosition||value<5){
            lastComboPulse=-1;
        }else if(value>previousCombo){
            // A chord advances the count by N and restarts the same pulse once.
            lastComboPulse=stamp;
        }
        previousCounter=counter;
        previousCombo=value;
        comboPosition=tick;
        if(lastComboPulse<0){DigitPose=ComboPose.Rest;return;}
        double seconds=Stopwatch.GetElapsedTime(lastComboPulse,stamp).TotalSeconds;
        DigitPose=PoseAt(seconds);
        if(seconds>=.2)lastComboPulse=-1;
    }

    // The far edge of the glyph moves farther than the baseline. Project both
    // so the centre, spacing and size change together while the title stays put.
    internal static ComboPose PoseAt(double seconds){
        if(!(seconds>0 && seconds<.2))return ComboPose.Rest;
        double p=.5*(1-Math.Cos(10*Math.PI*seconds));
        const double depth=247,baseline=600;
        const double tilt=1140.0/2386.0;
        const double eye=850.0, distance=856.0+eye*tilt;
        const double near=distance+baseline,far=near+depth;
        double push=18*p,stretch=1+.15*p;
        double nearNow=near+push,farNow=nearNow+depth*stretch;
        double spacing=(near+far)/(nearNow+farNow);
        double width=(1+.10*p)*spacing;
        double height=stretch*(near/nearNow)*(far/farNow);
        // Perspective with a 45 degree vertical field. The projection factor
        // already incorporates the change of slope of the viewing direction.
        const double k=eye*(1+tilt*tilt)*2.414213562373095/4;
        double rise=k*((nearNow-near)/(nearNow*near)+(farNow-far)/(farNow*far));
        return new(spacing,width,height,rise);
    }
}
