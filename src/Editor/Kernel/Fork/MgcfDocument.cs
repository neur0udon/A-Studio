using System.Globalization;
using System.Numerics;
using System.Text;

namespace ShortLab.Core.Text;

internal enum Section { Preamble, Meta, Header, Notes, Extension }
internal enum RowKind { Signature, Version, Section, Blank, Metadata, Timing, Note, Opaque }

// Numeric lexemes survive even when they exceed the precision of decimal.
// Calculate the base-ten coefficient only when a consumer needs it.
internal readonly record struct ExactDecimal
{
    public string Token { get; }
    internal ExactDecimal(string token)
    {
        var s = token.AsSpan();
        int marker = s.IndexOfAny('e','E');
        int exponent = 0;
        if (marker >= 0)
        {
            exponent = int.Parse(s[(marker+1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            s = s[..marker];
        }
        MantissaLength = s.Length;
        if (!s.IsEmpty && s[0] is '+' or '-') s = s[1..];
        int dot = s.IndexOf('.');
        if (s.IsEmpty || s.SequenceEqual(".") || (dot < 0
            ? s.ContainsAnyExceptInRange('0','9')
            : s[..dot].ContainsAnyExceptInRange('0','9') || s[(dot+1)..].ContainsAnyExceptInRange('0','9')))
            throw new FormatException("无效的精确十进制值");
        Scale = checked((dot == -1 ? 0 : s.Length - dot - 1) - exponent);
        Token = token;
    }
    private int MantissaLength { get; }
    public int Scale { get; }
    public BigInteger Coefficient => BigInteger.Parse(Token[..MantissaLength].Replace(".", ""), CultureInfo.InvariantCulture);
}

internal sealed record Note(string Kind, int Depth, int? ParentLine, string LongAttr, string Direction,
    string ExAttr, long Tick, int X, int Width, ExactDecimal Height, int Timeline, int Variation, int? OptionValue);
internal sealed record Timing(string Kind, long Position, int? Axis, ExactDecimal? Value,
    int? Numerator = null, int? Denominator = null);

internal sealed class Row
{
    internal Row(int number, int offset, Section section, RowKind kind, string[] fields, string ending,
                 Note? note = null, Timing? timing = null)
    {
        Number = number; ByteOffset = offset; Section = section; Kind = kind;
        Fields = Array.AsReadOnly(fields); Ending = ending; Note = note; Timing = timing;
    }
    public int Number { get; }
    public int ByteOffset { get; }
    public Section Section { get; }
    public RowKind Kind { get; }
    public IReadOnlyList<string> Fields { get; }
    public string Ending { get; }
    public Note? Note { get; }
    public Timing? Timing { get; }
}

internal sealed class MgcfDocument
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly HashSet<string> MetaKeys = new(
        ("TITLE ARTIST DESIGNER DIFFICULTY PLAYLEVEL WEATTRIBUTE CHARTCONST SONGID BGM BGMOFFSET " +
         "BGMPREVIEW JACKET BG BGSCENE BGSYNC FIELDCOL FIELDBG FIELDSCENE MAINTIL MAINBPM TUTORIAL " +
         "SOFFSET USECLICK EXLONG BGMWAITEND AUTHOR_LIST AUTHOR_SITES DLURL COPYRIGHT LICENSE")
         .Split(' '), StringComparer.Ordinal);

    private MgcfDocument(bool bom, List<Row> rows)
    {
        HasBom = bom;
        Rows = rows.AsReadOnly();
    }

    public bool HasBom { get; }
    public IReadOnlyList<Row> Rows { get; }

    public static MgcfDocument Parse(ReadOnlySpan<byte> bytes)
    {
        bool bom = bytes.StartsWith("\uFEFF"u8);
        int cursor = bom ? 3 : 0;
        var rows = new List<Row>();
        var ancestors = new List<int>();
        Section zone = Section.Preamble;
        int stage = 0;
        while (cursor < bytes.Length)
        {
            int start = cursor, number = rows.Count + 1;
            var rest = bytes[cursor..];
            int n = rest.IndexOfAny((byte)'\r', (byte)'\n');
            if (n == -1) n = rest.Length;
            cursor += n;
            string ending = "";
            if (cursor < bytes.Length)
            {
                ending = bytes[cursor] == '\n' ? "\n" : bytes[cursor..].StartsWith("\r\n"u8) ? "\r\n" : "\r";
                cursor += ending.Length;
            }
            try
            {
                var fields = Utf8.GetString(rest[..n]).Split('\t', StringSplitOptions.None);
                if (rest[..n].Contains((byte)0)) throw new FormatException("NUL 字节");
                string tag = fields[0];
                RowKind kind;
                Note? note = null;
                Timing? timing = null;
                if (number == 1)
                {
                    if (tag != "MGCF0" || fields.Length != 1) throw new FormatException("需要 MGCF0 文件头");
                    kind = RowKind.Signature;
                }
                else if (number == 2)
                {
                    if (fields is not ["VERSION", "2"]) throw new FormatException("需要 VERSION 2");
                    kind = RowKind.Version;
                }
                else if (n == 0) kind = RowKind.Blank;
                else if (tag == "BEGIN")
                {
                    if (fields.Length < 2 || fields[1] == "") throw new FormatException("区段名为空");
                    zone = fields[1] switch {
                        "META" when stage == 0 => Section.Meta,
                        "HEADER" when stage == 1 => Section.Header,
                        "NOTES" when stage == 2 => Section.Notes,
                        "META" or "HEADER" or "NOTES" => throw new FormatException("重复或乱序区段"),
                        _ => Section.Extension
                    };
                    if (zone != Section.Extension) stage++;
                    kind = RowKind.Section;
                }
                else if (zone == Section.Meta && MetaKeys.Contains(tag))
                {
                    if (fields.Length < 2) throw new FormatException("元信息缺少值列");
                    kind = RowKind.Metadata;
                }
                else if (zone == Section.Header && tag is "BPM" or "BEAT" or "TIL" or "SPDMOD")
                {
                    timing = ReadTiming(fields);
                    kind = RowKind.Timing;
                }
                else if (zone == Section.Notes)
                {
                    string key = tag.TrimStart('.');
                    int depth = tag.Length - key.Length;
                    if (key is "t" or "e" or "f" or "d" or "h" or "s" or "a" or "S" or "C")
                    {
                        if (fields.Length < 10) throw new FormatException("已知音符不足 10 列");
                        if (depth > ancestors.Count) throw new FormatException("缩进缺少父节点");
                        note = new(key, depth, depth > 0 ? ancestors[depth-1] : null,
                            fields[1], fields[2], fields[3], Int64(fields[4]), Int32(fields[5]),
                            Int32(fields[6]), new(fields[7]), Int32(fields[8]), Int32(fields[9]),
                            fields.Length > 10 && fields[10] != "" ? Int32(fields[10]) : null);
                        kind = RowKind.Note;
                    }
                    else kind = RowKind.Opaque;
                    // Unknown nodes can be ancestry anchors, but have no editable interpretation.
                    if (depth <= ancestors.Count)
                    {
                        ancestors.RemoveRange(depth, ancestors.Count-depth);
                        ancestors.Add(number);
                    }
                }
                else kind = RowKind.Opaque;
                rows.Add(new(number, start, zone, kind, fields, ending, note, timing));
            }
            catch (Exception e) when (e is FormatException or OverflowException or DecoderFallbackException)
            {
                throw new InvalidDataException($"第 {number} 行，字节 {start}，{e.Message}", e);
            }
        }
        if (stage != 3) throw new InvalidDataException("缺少 META、HEADER 或 NOTES 区段。");
        return new(bom, rows);
    }

    private static int Int32(string token) => int.Parse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    private static long Int64(string token) => long.Parse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    private static Timing ReadTiming(string[] f) => f switch {
        ["BEAT", var t, var n, var d, ..] => new("BEAT", Int64(t), null, null, Int32(n), Int32(d)),
        ["TIL", var a, var t, var s, ..] => new("TIL", Int64(t), Int32(a), new ExactDecimal(s)),
        ["BPM" or "SPDMOD", var t, var s, ..] => new(f[0], Int64(t), null, new ExactDecimal(s)),
        _ => throw new FormatException("节奏记录缺列")
    };

    // Deliberately no original byte buffer, source path or unchanged-document shortcut.
    public byte[] Rebuild()
    {
        var output = new StringBuilder();
        if (HasBom) output.Append('\uFEFF');
        foreach (var row in Rows)
        {
            for (int i = 0; i < row.Fields.Count; i++)
            {
                if (i > 0) output.Append('\t');
                output.Append(row.Fields[i]);
            }
            output.Append(row.Ending);
        }
        return Utf8.GetBytes(output.ToString());
    }
}
