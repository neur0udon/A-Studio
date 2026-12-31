#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AStudio;

internal static class CutR5
{

    // Splits a path into contiguous selected/unselected pieces and distributes actions by segment owner.
    internal static (RunsR5.Run Run, InkPath Path)[] Pieces(InkPath path, IEnumerable<int> indices)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(indices);

        var nodes = path.Nodes ?? throw new ArgumentException("Path nodes cannot be null.", nameof(path));
        if (nodes.Length < 2)
        {
            throw new ArgumentException("Path must contain at least two nodes.", nameof(path));
        }

        var runs = RunsR5.Split(nodes.Length - 1, indices);
        if (runs.Length == 0)
        {
            return Array.Empty<(RunsR5.Run Run, InkPath Path)>();
        }

        var runActions = DistributeActions(nodes, path.Actions, runs);
        var result = new (RunsR5.Run Run, InkPath Path)[runs.Length];

        for (int i = 0; i < runs.Length; i++)
        {
            var run = runs[i];
            int count = run.End - run.First + 1;
            var pieceNodes = new PenNode[count];
            Array.Copy(nodes, run.First, pieceNodes, 0, count);
            pieceNodes[0] = pieceNodes[0] with { Curve = 0, HideLineR8 = false };

            var source = runActions==null?path:path.WithHits81(runActions[i]);
            var piece = source with
            {
                Ex = run.First == 0 && path.Ex,
                TapEffectR8 = run.First == 0 ? path.TapEffectR8 : null,
                SharedHead813 = run.First == 0 && path.SharedHead813,
                Nodes = pieceNodes,
            };
            result[i] = (run, piece);
        }

        return result;
    }

    // Shifts a piece horizontally and in time, preserving null/empty action semantics and validating the result.
    internal static InkPath Shift(InkPath piece, double deltaX, long deltaT, bool custom)
    {
        ArgumentNullException.ThrowIfNull(piece);

        var nodes = piece.Nodes ?? throw new ArgumentException("Piece nodes cannot be null.", nameof(piece));
        if (!double.IsFinite(deltaX))
        {
            throw new ArgumentOutOfRangeException(nameof(deltaX), deltaX, "Horizontal shift must be finite.");
        }

        if (!custom && (Math.Truncate(deltaX) != deltaX || deltaX < int.MinValue || deltaX > int.MaxValue))
            throw new ArgumentException("Non-custom horizontal shift must be an integer.", nameof(deltaX));

        var shiftedNodes = new PenNode[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            if (deltaX != 0)
            {
                node = custom
                    ? node.AtCenter(node.AxisX + deltaX, piece.Pen == "line" ? 0 : node.Width)
                    : node.WithLaneR6(node.LaneX + deltaX, node.Width);
            }

            if (deltaT != 0)
            {
                node = node with { Tick = checked(node.Tick + deltaT) };
            }

            shiftedNodes[i] = node;
        }

        var shifted = piece with { Nodes = shiftedNodes, Actions = piece.Actions?.Select(t => checked(t + deltaT)).ToArray() };
        shifted.Validate();
        return shifted;
    }

    // Computes allowed [Left, Right] horizontal shift bounds, clamping to include 0 if already out of range.
    internal static (double Left, double Right) Limits(InkPath piece, bool custom, double min, double max)
    {
        ArgumentNullException.ThrowIfNull(piece);

        var nodes = piece.Nodes ?? throw new ArgumentException("Piece nodes cannot be null.", nameof(piece));
        if (nodes.Length == 0)
        {
            throw new ArgumentException("Piece must contain at least one node.", nameof(piece));
        }

        double left = double.NegativeInfinity, right = double.PositiveInfinity;
        foreach (var node in nodes)
        {
            var limits = SkyAxis108.Centres(min, max, node.Width);
            left = Math.Max(left, limits.Low - node.AxisX);
            right = Math.Min(right, limits.High - node.AxisX);
        }
        return (Math.Min(0, left), Math.Max(0, right));
    }

    // A regular grid moves by whole keys. Clamp the displacement instead
    // of clipping individual nodes, preserving their fractional offsets.
    internal static double ClampShift(double delta, double low, double high, bool custom) =>
        custom ? Math.Clamp(delta, low, high) : Math.Clamp(delta, Math.Ceiling(low), Math.Floor(high));

    // Both actions and segment runs are ordered. Advance one cursor, never
    // scan all actions again after a cut or duplicate an event on an edge.
    static long[][]? DistributeActions(PenNode[] nodes, long[]? actions, RunsR5.Run[] runs)
    {
        if (actions is null) return null;
        var result = new long[runs.Length][];
        var times = actions.Length == 0 ? [] : nodes.Select(n => n.Tick).ToArray();
        int at = 0;
        for (int i = 0; i < runs.Length; i++)
        {
            int start = at;
            while (at < actions.Length)
            {
                int segment = RunsR5.Owner(times, actions[at]);
                if (segment < runs[i].First) throw new InvalidDataException("Action 未绑定到有效线段。");
                if (segment >= runs[i].End) break;
                at++;
            }
            result[i] = actions[start..at];
        }
        if (at != actions.Length) throw new InvalidDataException("Action 超出线段范围。");
        return result;
    }
}
