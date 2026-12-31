using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AStudio;

// This recognizes the exact, empty A91 skeleton only. A marker in an edited
// chart, or a missing column witness in an old V2 chart, confers no authority.
internal static class BlankSeed
{
    internal const string Difficulty = "3";

    internal static string SongId(string layout, Guid id)
    {
        if (layout is not ("B" or "T" or "G"))
            throw new ArgumentException("空白稿仅支持 B、T 或 G。", nameof(layout));
        if (id == Guid.Empty)
            throw new ArgumentException("空白稿编号不能为零。", nameof(id));
        return $"AS91-{layout}-{id:N}";
    }

    internal static byte[] Create(string layout, Guid id)
    {
        string song = SongId(layout, id);
        // A short display check for a mismatched identity, not a signature.
        var check = SHA256.HashData(Encoding.ASCII.GetBytes(song));
        string title = $"A Studio 91 {layout} {Convert.ToHexStringLower(check.AsSpan(0, 6))}";
        if (layout == "B") return Binary(song, title);
        return Encoding.UTF8.GetBytes(
            "MGCF0\nVERSION\t2\nBEGIN\tMETA\n" +
            $"TITLE\t{title}\nDIFFICULTY\t{Difficulty}\nSONGID\t{song}\n" +
            "MAINTIL\t0\nMAINBPM\t120\nBEGIN\tHEADER\n" +
            "BPM\t0\t120\nBEAT\t0\t4\t4\nBEGIN\tNOTES\n");
    }

    internal static bool TryRead(ReadOnlySpan<byte> bytes, out string layout, out Guid id)
    {
        layout = "";
        id = Guid.Empty;
        // Bound the probe before looking at any file-provided content. The
        // locator merely extracts candidate inputs to the canonical writer.
        if (bytes.Length is < 39 or > 1024) return false;
        int start = bytes.IndexOf("AS91-"u8);
        if (start < 0 || bytes.Length - start < 39) return false;
        var song = bytes.Slice(start, 39);
        string? candidate = song[5] switch { (byte)'B' => "B", (byte)'T' => "T", (byte)'G' => "G", _ => null };
        if (candidate == null || song[6] != '-' ||
            !Guid.TryParseExact(Encoding.ASCII.GetString(song[7..]), "N", out var key) ||
            key == Guid.Empty || !bytes.SequenceEqual(Create(candidate, key))) return false;
        layout = candidate;
        id = key;
        return true;
    }

    static byte[] Binary(string song, string title)
    {
        using var memory = new MemoryStream();
        using var w = new BinaryWriter(memory, Encoding.UTF8, leaveOpen: true);

        void Integer(ushort value) { w.Write((ushort)1); w.Write(value); }
        void Real(double value) { w.Write((ushort)3); w.Write((ushort)0); w.Write(value); }
        void Text(string value)
        {
            var utf8 = Encoding.UTF8.GetBytes(value);
            w.Write((ushort)4);
            w.Write(checked((ushort)utf8.Length));
            w.Write(utf8);
        }
        long Begin(ReadOnlySpan<byte> tag)
        {
            w.Write(tag);
            w.Write(0);
            return memory.Position;
        }
        void End(long payload)
        {
            long end = memory.Position;
            memory.Position = payload - 4;
            w.Write(checked((int)(end - payload)));
            memory.Position = end;
        }

        long file = Begin("MGXC"u8);
        w.Write(4u);
        long meta = Begin("meta"u8);
        w.Write("titl"u8); Text(title);
        w.Write("diff"u8); Integer(ushort.Parse(Difficulty, CultureInfo.InvariantCulture));
        w.Write("sgid"u8); Text(song);
        w.Write("mtil"u8); Integer(0);
        w.Write("mbpm"u8); Real(120);
        w.Write(0L);
        End(meta);

        long events = Begin("evnt"u8);
        w.Write("beat"u8); Integer(0); Integer(4); Integer(4); w.Write(0);
        w.Write("bpm "u8); Integer(0); Real(120); w.Write(0);
        End(events);
        w.Write("dat2"u8); w.Write(0);
        End(file);
        return memory.ToArray();
    }
}
