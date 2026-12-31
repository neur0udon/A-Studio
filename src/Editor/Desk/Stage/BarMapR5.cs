#nullable enable

using System;
using System.Collections.Immutable;

namespace AStudio;

// Bidirectional coordinate map for a 16-bar overview with variable bar lengths.
internal static class BarMapR5
{
    private const double WindowBars = DeskOverviewScale.MeasureCount110;
    private const int LastEdgeIndex = DeskOverviewScale.MeasureCount110 + 1;

    // Binary search for continuous bar coordinate in [0, 17].
    internal static double Local(ImmutableArray<long> edges, double tick)
    {
        if (tick <= edges[0])
            return 0.0;
        if (tick >= edges[LastEdgeIndex])
            return LastEdgeIndex;

        int lo = 0;
        int hi = LastEdgeIndex;
        while (lo + 1 < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (edges[mid] <= tick)
                lo = mid;
            else
                hi = mid;
        }

        long start = edges[lo];
        return lo + (tick - start) / (edges[lo + 1] - start);
    }

    internal static double Fraction(ImmutableArray<long> edges, double offset, double tick) =>
        Math.Clamp((Local(edges, tick) - offset) / WindowBars, 0.0, 1.0);

    // Inverse linear interpolation from normalized window fraction to unrounded tick.
    internal static double Raw(ImmutableArray<long> edges, double offset, double fraction)
    {
        double local = offset + Math.Clamp(fraction, 0.0, 1.0) * WindowBars;
        if (local <= 0.0)
            return edges[0];
        if (local >= LastEdgeIndex)
            return edges[LastEdgeIndex];

        int bar = (int)local;
        long start = edges[bar];
        return start + (local - bar) * (edges[bar + 1] - start);
    }
}
