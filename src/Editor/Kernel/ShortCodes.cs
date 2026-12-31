namespace ShortLab.Core.Editing;

// The numeric enum is internal. Only paired (kind, direction) values travel on disk.
internal enum Variant {
    ExUp, ExDown, ExCentre, Flick, Damage, ExLeft, ExRight, ExRotateLeft,
    ExRotateRight, ExInOut, FlickAuto, FlickLeft, FlickRight, Tap, AirUC
}

internal readonly record struct ShortCode(Variant Kind, string Token, string Dir, byte Type, byte Direction);

internal static class ShortCodes
{
    // P01, D01-07 and I01-02. OI was migrated to C by Margrete, so it has no entry.
    // F01-04 and J01/J04. Re-selecting auto changes N to A. Never merge these values.
    static readonly ShortCode[] table = [
        new(Variant.ExUp,          "e","U",  2, 2),
        new(Variant.ExDown,        "e","D",  2, 3),
        new(Variant.ExCentre,      "e","C",  2, 4),
        new(Variant.ExLeft,        "e","L",  2, 5),
        new(Variant.ExRight,       "e","R",  2, 6),
        new(Variant.ExRotateLeft,  "e","RL", 2,11),
        new(Variant.ExRotateRight, "e","RR", 2,12),
        new(Variant.ExInOut,       "e","IO", 2,13),
        new(Variant.Flick,         "f","N",  3, 0),
        new(Variant.FlickAuto,     "f","A",  3, 1),
        new(Variant.FlickLeft,     "f","L",  3, 5),
        new(Variant.FlickRight,    "f","R",  3, 6),
        new(Variant.Damage,        "d","N",  4, 0),
        new(Variant.Tap,           "t","N",  1, 0),
        new(Variant.AirUC,         "a","UC", 7, 0)
    ];
    static readonly Dictionary<Variant,ShortCode> byKind = table.ToDictionary(c=>c.Kind);
    static readonly Dictionary<(string,string),Variant> byText = table.ToDictionary(c=>(c.Token,c.Dir),c=>c.Kind);
    static readonly Dictionary<(byte,byte),Variant> byNumber = table.ToDictionary(c=>(c.Type,c.Direction),c=>c.Kind);
    static ShortCodes(){
        if (!Enum.GetValues<Variant>().ToHashSet().SetEquals(byKind.Keys))
            throw new InvalidOperationException("incomplete variant map");
    }
    internal static ShortCode Get(Variant k) => byKind.TryGetValue(k,out var c) ? c :
        throw new ChartEditException("TYPE","unproven short kind");
    internal static Variant? From(string token,string dir) =>
        byText.TryGetValue((token,dir),out var k)? k : null;
    internal static Variant? From(byte type,byte dir) =>
        byNumber.TryGetValue((type,dir),out var k)? k : null;
}
