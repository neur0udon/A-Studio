using Avalonia;

namespace AStudio;

internal static class RingGeometry
{
    private const double MaxRadius = 135, Margin = 8, ItemRatio = 0.67;
    internal const double CancelRatio = 0.31;

    internal static (Point Center, double Radius) Fit(Point start, double width, double height)
    {
        double w = double.IsFinite(width) && width > 0 ? width : 0;
        double h = double.IsFinite(height) && height > 0 ? height : 0;
        double half = double.Min(w, h) * 0.5;
        double radius = half > 0 ? double.Clamp(half - Margin, double.Min(half * 0.5, 1), MaxRadius) : 0;
        double pad = radius + Margin;
        double sx = double.IsFinite(start.X) ? start.X : w * 0.5;
        double sy = double.IsFinite(start.Y) ? start.Y : h * 0.5;
        double cx = pad >= w - pad ? w * 0.5 : double.Clamp(sx, pad, w - pad);
        double cy = pad >= h - pad ? h * 0.5 : double.Clamp(sy, pad, h - pad);
        return (new Point(cx, cy), radius);
    }

    internal static double Angle(int index, int count, double offset) =>
        count > 0 ? offset + index * (double.Tau / count) : offset;

    // All pages share the visible hub, including after a pointer recenter.
    internal static int Index(Point center, Point at, double radius, int count, double offset)
    {
        if (count <= 0 || !double.IsFinite(radius) || radius <= 0 || !double.IsFinite(offset)
            || !double.IsFinite(center.X) || !double.IsFinite(center.Y)
            || !double.IsFinite(at.X) || !double.IsFinite(at.Y))
            return -1;
        double dx = at.X - center.X, dy = at.Y - center.Y;
        double distance=double.Hypot(dx,dy);
        if(distance>radius+1e-7||distance<=radius*CancelRatio+1e-7)return -1;
        if (count == 1) return 0;
        double turn = (double.Atan2(dx, -dy) - offset) / double.Tau;
        turn -= double.Floor(turn);
        return (int)double.Floor(turn * count + 0.5) % count;
    }

    internal static Point At(Point center, double radius, int index, int count, double offset)
    {
        (double sin, double cos) = double.SinCos(Angle(index, count, offset));
        double d = radius * ItemRatio;
        return new Point(center.X + sin * d, center.Y - cos * d);
    }
}
