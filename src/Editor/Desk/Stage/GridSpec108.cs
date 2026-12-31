using System;
using System.Collections.Generic;
using System.Globalization;

namespace AStudio;

internal sealed class SkyAxis108
{
    const int Limit = 2048;
    const decimal Quantum = 0.000001m;
    internal double[] Stops { get; }
    internal double Min => Stops[0];
    internal double Max => Stops[^1];

    SkyAxis108(SortedSet<decimal> points)
    {
        Stops = new double[points.Count];
        int index = 0;
        foreach (decimal p in points) Stops[index++] = (double)p;
    }

    internal double Snap(double actual)=>Nearest(Stops,actual);
    static double Nearest(double[] stops,double actual)
    {
        if (!double.IsFinite(actual)) throw new ArgumentOutOfRangeException(nameof(actual));
        int index = Array.BinarySearch(stops, actual);
        if (index >= 0) return stops[index];
        int right = ~index;
        if (right == 0) return stops[0];
        if (right == stops.Length) return stops[^1];
        double lo = stops[right - 1], hi = stops[right];
        // A decimal midpoint such as 0.15 must snap upward between 0.1 and 0.2.
        double delta = (actual - lo) - (hi - actual);
        if (Math.Abs(delta) < 1e-12)
            return 2m * (decimal)actual >= (decimal)lo + (decimal)hi ? hi : lo;
        return delta > 0 ? hi : lo;
    }

    // Unit-tagged settings distinguish a physical range from legacy (normalised)
    // values even when the user intentionally enters the range 0>1.
    const string Units91="abs:";
    internal static string? Store(string? value)=>value==null?null:Units91+value;
    internal static string Display(string? value,int unit,string fallback){
        if(value==null)return fallback;
        if(value.StartsWith(Units91,StringComparison.Ordinal))return value[Units91.Length..];
        return System.Text.RegularExpressions.Regex.Replace(value,@"[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)",m=>
            (decimal.Parse(m.Value,CultureInfo.InvariantCulture)*unit).ToString("0.###########################",CultureInfo.InvariantCulture));
    }
    internal static SkyAxis108 Parse(string raw,double unit)=>
        raw.StartsWith(Units91,StringComparison.Ordinal)?ParseInput813(raw[Units91.Length..],unit):ParseAxis(raw,unit,false);
    internal static SkyAxis108 ParseInput813(string raw,double unit)=>ParseAxis(raw,unit,true);

    // A key covers [centre - width/2, centre + width/2]. It is the span
    // that must fit. A widthless rail must be strictly inside the two edges.
    internal static (double Low,double High) Centres(double left,double right,int width){
        if(width==0)return ((Math.Floor(left*2)+1)*.5,(Math.Ceiling(right*2)-1)*.5);
        return (Math.Ceiling(left)+width*.5,Math.Floor(right)-width*.5);
    }
    readonly Dictionary<int,double[]> validCentres=new();
    internal double[] Centres(int width){
        if(validCentres.TryGetValue(width,out var saved))return saved;
        var (lo,hi)=Centres(Min,Max,width);
        if(hi<lo)return validCentres[width]=[];
        var usable=new SortedSet<double>{lo,hi};
        foreach(double stop in Stops){
            if(stop<=Min||stop>=Max)continue;
            // A one-lane lattice with an odd key needs half-lane centres.
            double centre=width==0?Math.Floor(stop*2+.5)*.5:Math.Floor(stop-width*.5+.5)+width*.5;
            if(centre>=lo&&centre<=hi)usable.Add(centre);
        }
        return validCentres[width]=usable.ToArray();
    }
    internal double? SnapCentre(double actual,int width){
        var valid=Centres(width);
        return valid.Length==0?null:Nearest(valid,actual);
    }
    static SkyAxis108 ParseAxis(string raw, double unit, bool newInput)
    {
        if (unit != 16 && unit != 8) throw new FormatException("网格单位只能是 16 或 8。");
        if (string.IsNullOrWhiteSpace(raw)) throw new FormatException("请输入网格范围和步长。");
        if (raw.Length > 65536) throw new FormatException("网格表达式过长。");
        bool xAxis = unit == 16;
        decimal scale = newInput ? 1m : (decimal)unit;
        decimal bound = newInput ? (xAxis ? 1024m : 512m) : 64m;
        var points = new SortedSet<decimal>();
        const string syntax = "请按 起点>终点/步长@原点;附加点 填写，原点和附加点可省略。";

        decimal Read(string field, bool step = false)
        {
            string token = field.Trim();
            const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
            if (token.Length == 0 || token.Length > 28 || token.Contains('\0') ||
                !decimal.TryParse(token, style, CultureInfo.InvariantCulture, out decimal value))
                throw new FormatException("请输入有效数字，小数点请用英文句点。");
            if (step)
            {
                if (value <= 0) throw new FormatException("步长必须大于 0。");
                if (value > bound*2) throw new FormatException("步长超过坐标轴范围。");
                if (value * scale < Quantum) throw new FormatException("步长过小，请增大步长。");
            }
            else if (value < (xAxis || newInput ? -bound : 0m) || value > bound)
                throw new FormatException($"坐标范围为 {((xAxis || newInput) ? -bound : 0m)} 到 {bound}。");
            if(newInput&&value!=Round(value))throw new FormatException("最多保留 6 位小数。");
            return value * scale;
        }

        static decimal Round(decimal p) => decimal.Round(p, 6, MidpointRounding.AwayFromZero);
        void Add(decimal p)
        {
            if (points.Add(Round(p)) && points.Count > Limit)
                throw new FormatException("单轴最多 2048 个吸附点，请增大步长或缩小范围。");
        }

        foreach (string group in raw.Split('|'))
        {
            string[] parts = group.Split(';');
            string[] range = parts[0].Split('/');
            if(newInput&&range.Length==1)range=[range[0],"1"];
            if (range.Length != 2) throw new FormatException(syntax);
            string[] bounds = range[0].Split('>');
            string[] spacing = range[1].Split('@');
            if (bounds.Length != 2 || spacing.Length > 2) throw new FormatException(syntax);
            decimal start = Read(bounds[0]), end = Read(bounds[1]);
            if (start >= end) throw new FormatException("起点必须小于终点。");
            if (Round(start) == Round(end)) throw new FormatException("网格范围过小，请拉开起点和终点。");
            decimal step = Read(spacing[0], true);
            decimal origin = spacing.Length == 2 ? Read(spacing[1]) : start;
            Add(start);
            Add(end);
            // Find the first point in range directly, even for an origin far outside it.
            decimal first = start + (origin - start) % step;
            if (first < start) first += step;
            for (decimal p = first; p < end; p += step) Add(p);
            for (int i = 1; i < parts.Length; ++i) Add(Read(parts[i]));
        }
        var result=new SkyAxis108(points);
        if(newInput&&xAxis&&result.Centres(0).Length==0)
            throw new FormatException("X 两端是边界，请至少留一个可放置的半格中心。");
        return result;
    }
}
