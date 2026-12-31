#nullable enable

using System;

namespace AStudio;

internal static class MargreteGrid
{
    private const double Eps = 1e-10;

    internal static bool TrySpan(double left, int width, out int x)
    {
        x = 0;
        if (width < 1 || width > 16 || !double.IsFinite(left) || left < -Eps || left > 16.0 + Eps)
            return false;
        int ix = (int)Math.Round(left);
        if (Math.Abs(left - ix) > Eps || ix < 0 || ix > 16 - width)
            return false;
        x = ix;
        return true;
    }

    internal static bool TryCentre(double centre, int preferredWidth, out int x, out int w)
    {
        x = 0;
        w = 0;
        if (!double.IsFinite(centre) || centre < 0.5 - Eps || centre > 15.5 + Eps)
            return false;
        int c2 = (int)Math.Round(centre * 2.0);
        if (c2 < 1 || c2 > 31 || Math.Abs(centre - c2 * 0.5) > Eps)
            return false;
        int wMin = (c2 & 1) == 0 ? 2 : 1;
        int wMax = c2 <= 16 ? c2 : 32 - c2;
        int chosen = preferredWidth < 1 || preferredWidth > 16 || preferredWidth <= wMin
            ? wMin
            : preferredWidth >= wMax
                ? wMax
                : ((preferredWidth ^ c2) & 1) == 0 ? preferredWidth : preferredWidth - 1;
        x = (c2 - chosen) >> 1;
        w = chosen;
        return true;
    }

    internal static bool TryHeight(double z, out int tenths)
    {
        tenths = 0;
        if (!double.IsFinite(z) || z < -Eps || z > 8.0 + Eps)
            return false;
        int t = (int)Math.Round(z * 10.0);
        if (t < 0 || t > 80 || Math.Abs(z - t / 10.0) > Eps)
            return false;
        tenths = t;
        return true;
    }
}
