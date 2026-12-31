using System;
using System.Collections.Generic;

namespace AStudio;

internal readonly record struct TickRangeR7
{
    internal long From { get; }
    internal long To { get; }

    internal TickRangeR7(long a, long b)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(a);
        ArgumentOutOfRangeException.ThrowIfNegative(b);
        From = Math.Min(a, b);
        To = Math.Max(a, b);
    }

    internal bool Contains(long tick) => tick >= From && tick <= To;

    internal bool Overlaps(long start, long end)
    {
        long segFrom = start <= end ? start : end;
        long segTo = start <= end ? end : start;

        // 零长段（含同刻直角段）按单点处理，落入闭区间即命中。
        if (segFrom == segTo)
        {
            return Contains(segFrom);
        }

        // 单点选区只要落在线段闭区间内（含两端）即命中。
        if (From == To)
        {
            return From >= segFrom && From <= segTo;
        }

        // 非零段与非零区间须有正长度交集，仅接触端点不计入以避免多删外侧段。
        return segFrom < To && segTo > From;
    }

    internal IEnumerable<int> Segments(InkPath path)
    {
        if (path is null || path.Nodes is not { Length: >= 2 } nodes)
        {
            yield break;
        }

        for (int i = 0; i < nodes.Length - 1; i++)
        {
            if (Overlaps(nodes[i].Tick, nodes[i + 1].Tick))
            {
                yield return i;
            }
        }
    }
}
