#nullable enable

using System;

namespace AStudio;

internal static class MargreteAirCode
{
    internal static string? FromBinary(byte direction) => direction switch
    {
        2 => "arrow-UC",
        3 => "arrow-DC",
        7 => "arrow-UL",
        8 => "arrow-UR",
        9 => "arrow-DL",
        10 => "arrow-DR",
        _ => null,
    };

    internal static string? FromText(string? raw) => raw switch
    {
        "U" => "arrow-UC",
        "D" => "arrow-DC",
        "UL" => "arrow-UL",
        "UR" => "arrow-UR",
        "DL" => "arrow-DL",
        "DR" => "arrow-DR",
        _ => null,
    };

    internal static bool TryEncode(string? pen, out string text, out byte binary)
    {
        switch (pen)
        {
            case "arrow-UC": text = "U"; binary = 2; return true;
            case "arrow-DC": text = "D"; binary = 3; return true;
            case "arrow-UL": text = "UL"; binary = 7; return true;
            case "arrow-UR": text = "UR"; binary = 8; return true;
            case "arrow-DL": text = "DL"; binary = 9; return true;
            case "arrow-DR": text = "DR"; binary = 10; return true;
            default: text = string.Empty; binary = 0; return false;
        }
    }
}
