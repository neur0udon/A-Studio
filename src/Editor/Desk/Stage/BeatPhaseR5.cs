namespace AStudio;

// Read the exact transport position, including fractional ticks. Quantizing
// this phase to a beat (or a tick) makes the whole overview move in steps.
internal static class BeatPhaseR5 {
    internal static double At(double tick,long start,long end)=>
        end>start?Math.Clamp((tick-start)/(end-start),0,1):0;
}
