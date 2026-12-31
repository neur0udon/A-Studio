using System.Buffers.Binary;
using System.Text;

namespace Chuni.Core;

public enum ChartKind { Unknown, Mgcf0, MgxcBinary }
public enum Access { Reject, InspectText, PreserveOnly }

// Null means "not counted". In particular a binary document is never a blank chart.
public sealed record Detection(ChartKind Kind, Access Mode, string Code, string Message,
    int? Notes = null, int? Version = null, bool Utf8Bom = false, int? Line = null);

public static class FormatDetector
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static Detection Detect(ReadOnlySpan<byte> source)
    {
        if (source.IsEmpty) return Reject("EMPTY", "文件为空。");
        if (source.StartsWith("MGXC"u8)) return InspectBinary(source);

        bool bom = source.StartsWith("\uFEFF"u8);
        var bytes = bom ? source[3..] : source;
        if ("MGCF0"u8.StartsWith(bytes) || "MGXC"u8.StartsWith(bytes))
            return Reject("SHORT_MAGIC", "文件头不完整。");
        if (!bytes.StartsWith("MGCF0"u8))
            return Reject("UNKNOWN_MAGIC", "未识别文件头，禁止送入文本解析器。");

        try { return InspectText(StrictUtf8.GetString(bytes), bom); }
        catch (DecoderFallbackException)
        {
            return new(ChartKind.Mgcf0, Access.Reject, "INVALID_UTF8",
                "文本不是有效 UTF-8，未猜测编码。", Utf8Bom: bom);
        }
    }

    private static Detection Reject(string code, string message) =>
        new(ChartKind.Unknown, Access.Reject, code, message);

    private static Detection InspectBinary(ReadOnlySpan<byte> bytes)
    {
        const ChartKind kind = ChartKind.MgxcBinary;
        if (bytes.Length < 12)
            return new(kind, Access.Reject, "BINARY_SHORT", "MGXC 标记后不足 8 字节，疑似截断。");

        // Observed in AI.mgxc. A consistency check only; not a claim about other dialects.
        uint candidate = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        if (candidate != bytes.Length - 8)
            return new(kind, Access.Reject, "BINARY_SIZE_UNCONFIRMED",
                "与已观测的字节数关系不符，可能为截断或不同布局。");
        return new(kind, Access.PreserveOnly, "BINARY_PROTECTED",
            "二进制 MGXC，仅识别容器特征。版本和音符数量未知，禁止编辑。");
    }

    private static Detection InspectText(string text, bool bom)
    {
        int line = 0, phase = 0, count = 0;
        int? version = null;
        Detection Error(string code, string message) =>
            new(ChartKind.Mgcf0, Access.Reject, code, message, null, version, bom, line);

        foreach (var row in text.AsSpan().EnumerateLines())
        {
            line++;
            if (row.Contains('\0')) return Error("NUL", "发现 NUL 字节。");
            if (line == 1)
            {
                if (!row.SequenceEqual("MGCF0")) return Error("BAD_MAGIC", "文本标记不完整或带额外内容。");
                continue;
            }
            if (line == 2)
            {
                if (!row.StartsWith("VERSION\t") || !int.TryParse(row[8..],
                    System.Globalization.NumberStyles.None, null, out var v))
                    return Error("BAD_VERSION", "缺少有效 VERSION 行。");
                version = v;
                if (!row.SequenceEqual("VERSION\t2"))
                    return Error("UNSUPPORTED_VERSION", "尚未支持此版本的 MGCF0。");
                continue;
            }
            if (row.IsEmpty) continue;
            if (row.StartsWith("BEGIN\t"))
            {
                bool ok = phase switch {
                    0 => row.SequenceEqual("BEGIN\tMETA"),
                    1 => row.SequenceEqual("BEGIN\tHEADER"),
                    2 => row.SequenceEqual("BEGIN\tNOTES"),
                    _ => false
                };
                if (!ok) return Error("SECTION_ORDER", "区段重复、次序异常或存在未知区段。");
                phase++;
            }
            else if (phase == 0) return Error("NO_SECTION", "记录缺少所属区段。");
            else if (phase == 3)
            {
                if (row.Count('\t') < 9) return Error("SHORT_NOTE", "NOTES 记录不足 10 列，疑似截断或未支持的布局。");
                count++;
            }
        }
        if (version is null) return Error("BAD_VERSION", "未读到版本。");
        if (phase != 3) return Error("INCOMPLETE_SECTIONS", "缺少 META、HEADER 或 NOTES 区段。");
        return new(ChartKind.Mgcf0, Access.InspectText, "TEXT_V2",
            "通过文本结构初检，尚未验证音符语义。", count, version, bom);
    }
}
