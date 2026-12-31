using System;

namespace AStudio;

internal static class MargreteInterval
{
    internal static bool TryEncode(long start, long end, ReadOnlySpan<long> hits, out uint interval)
    {
        interval = 0;
        if (start < 0 || end < start || end > uint.MaxValue) return false;
        if (hits.IsEmpty) return true;
        if (hits[0] != start) return false;
        if (hits.Length == 1)
        {
            interval = int.MaxValue;
            return true;
        }

        long second = hits[1];
        if (second <= start || second > end) return false;
        long step = second - start;
        if (step >= int.MaxValue || (end - start) / step + 1 != hits.Length) return false;

        long expected = second;
        for (int i = 2; i < hits.Length; i++)
        {
            expected += step;
            if (hits[i] != expected) return false;
        }

        interval = (uint)step;
        return true;
    }
}
