#nullable enable

using System;

namespace AStudio;

// Headless model for toggling note point key states.
internal static class NotePointR5
{
    internal static bool? Value(InkPath path, int index)
    {
        ArgumentNullException.ThrowIfNull(path);
        if ((uint)index >= (uint)path.Nodes.Length) return null;
        // The native interval owns the entire chain. Keep the per-node
        // flags untouched so switching back restores the exact selection.
        if (path.Pen == "crush" && path.CrushInterval.HasValue) return null;
        if (path.Pen is "slide" or "crush") return !path.Nodes[index].Guide;
        if (path.Pen is not ("line" or "airhold") || path.Nodes.Length < 2 || index != path.Nodes.Length - 1) return null;

        bool hasAction = Array.BinarySearch(SkyChange109.Hits(path), path.Last) >= 0;
        // Disallow adding an action at the head tick, while still allowing removal.
        return !hasAction && path.Last <= path.First ? null : hasAction;
    }

    internal static InkPath Set(InkPath path, int index, bool enabled)
    {
        bool? current = Value(path, index);
        if (current is null) throw new InvalidOperationException("当前节点不支持切换按键开关。");
        if (current.Value == enabled) return path;

        InkPath next;
        if (path.Pen is "slide" or "crush")
        {
            var nodes = (PenNode[])path.Nodes.Clone();
            nodes[index] = nodes[index] with { Guide = !enabled };
            bool ex = path.Ex && !(path.Pen == "slide" && index == 0 && !enabled);
            next = path with { Ex = ex, TapEffectR8 = ex ? path.TapEffectR8 : null, Nodes = nodes };
        }
        else if (path.Last > path.First)
        {
            next = SkyChange109.Toggle(path, path.Last);
        }
        else
        {
            // Explicit removal when the tail tick coincides with the head tick.
            long[] actions = Array.FindAll(SkyChange109.Hits(path), tick => tick != path.Last);
            next = path.WithHits81(actions);
        }

        next.Validate();
        return next;
    }
}
