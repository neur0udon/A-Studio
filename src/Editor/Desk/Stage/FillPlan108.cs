using System;
using System.Collections.Generic;

namespace AStudio;

internal static class FillPlan108
{
    const int Limit = 1024;
    const string TooMany = "一次最多填充 1024 个音符（含两端），请降低节拍密度或缩短范围。";

    internal static Shape[] Make(PerspectiveData data, Shape first, Shape last, int divisions, int curve, Variant kind)=>
        Interpolate(data,first,last,divisions,curve,curve,kind,0,16);

    internal static Shape[] Interpolate(PerspectiveData data, Shape first, Shape last, int divisions,
        int centerCurve, int widthCurve, Variant kind, int left, int right)
    {
        if (first.Tick == last.Tick) throw new InvalidOperationException("两个落点在同一时刻，请选择不同拍点。");
        if (first.Tick > last.Tick) (first, last) = (last, first);
        if (first.Tick < 0 || last.Tick > DeskMotion.Limit)
            throw new InvalidOperationException("落点超出谱面时间范围。");
        if (divisions < 1) throw new InvalidOperationException("节拍密度请输入大于零的整数。");
        if (!PenCurve.Valid813("slide",centerCurve) || !PenCurve.Valid813("slide",widthCurve))
            throw new InvalidOperationException("请选择有效的缓动类型。");
        if (left<0 || right>16 || right<=left || first.Width<1 || last.Width<1 ||
            first.Width>right-left || last.Width>right-left)
            throw new InvalidOperationException("键宽超出当前地面网格范围。");
        if (kind is not (Variant.Tap or Variant.ExUp or Variant.FlickAuto))
            throw new InvalidOperationException("仅支持填充 Tap、EX Tap 或 Flick。");

        long span = last.Tick - first.Tick;
        int parts = Math.Min(divisions, GridDensity.EveryTick);
        // Even a whole-note beat has at most this many ticks per subdivision.
        // Reject enormous selections before opening a fine grid iterator.
        long widest = (1920 + parts - 1) / parts;
        if (span > Limit * (widest + 1)) throw new InvalidOperationException(TooMany);

        var notes = new List<Shape>();
        double x0=first.X+first.Width*.5, x1=last.X+last.Width*.5;
        static int Nearest(double v) => (int)Math.Floor(v+.5+1e-9);
        void Place(long tick)
        {
            if (notes.Count >= Limit) throw new InvalidOperationException(TooMany);
            // Use the actual grid times, including partial beats at either end.
            // The rounded width determines whether a legal centre is integral
            // or half-integral. Bound Back/Elastic only at the usable edges.
            double t = (tick-first.Tick)/(double)span;
            double center=x0+(x1-x0)*PenCurve.Weight(centerCurve,t);
            double size=first.Width+(last.Width-first.Width)*PenCurve.Weight(widthCurve,t);
            int width=Math.Clamp(Nearest(size),1,right-left);
            int x=Math.Clamp(Nearest(center-width*.5),left,right-width);
            notes.Add(new Shape(kind, tick, x, width));
        }

        Place(first.Tick);
        // Lines is normally thinned for drawing. Four logical units per tick
        // exposes every representable grid mark at its exact meter origin.
        foreach (var mark in data.Grid.Lines(first.Tick, last.Tick, span * 4d, parts))
        {
            if (mark.Tick <= notes[^1].Tick || mark.Tick >= last.Tick) continue;
            if (notes.Count >= Limit - 1) throw new InvalidOperationException(TooMany);
            Place(mark.Tick);
        }
        Place(last.Tick);
        return notes.ToArray();
    }
}
