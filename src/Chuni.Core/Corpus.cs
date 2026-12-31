using System.Security.Cryptography;

namespace Chuni.Core;

public sealed record Entry(string Path, long Bytes, string Sha256, int Notes);
public sealed record Sample(string Path, long Bytes, string Sha256, Detection Detection, bool ExtensionMismatch);
public sealed record Issue(string Code, string Path, string Detail);
public sealed record Inventory(List<Entry> Entries, List<Issue> Issues, int Discovered);

public static class Corpus
{
    // More than 100 times the largest current chart. Never allocate based on a binary header.
    private const int MaxBytes = 64 * 1024 * 1024;

    public static byte[] ReadBytes(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length > MaxBytes) throw new InvalidDataException("文件超过 M0.1 的 64 MiB 初检上限。");
        byte[] raw = new byte[checked((int)input.Length)];
        input.ReadExactly(raw);
        if (input.ReadByte() != -1) throw new IOException("读取期间长度发生变化。");
        return raw;
    }

    public static Sample Probe(string path)
    {
        var raw = ReadBytes(path);
        return new(path, raw.Length, Convert.ToHexStringLower(SHA256.HashData(raw)),
            FormatDetector.Detect(raw), !Path.GetExtension(path).Equals(".mgxc", StringComparison.OrdinalIgnoreCase));
    }

    // Do not follow junctions or use paths from a manifest to open files.
    public static Inventory Scan(string root)
    {
        root = Path.GetFullPath(root);
        var entries = new List<Entry>();
        var issues = new List<Issue>();
        int total = 0;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var folder))
        {
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            {
                issues.Add(new("LINK", Path.GetRelativePath(root, folder), "未跟随目录链接。"));
                continue;
            }
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    pending.Push(path);
                    continue;
                }
                if (!Path.GetExtension(path).Equals(".mgxc", StringComparison.OrdinalIgnoreCase)) continue;
                total++;
                string name = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    issues.Add(new("LINK", name, "未跟随文件链接。"));
                    continue;
                }
                try
                {
                    Sample s = Probe(path);
                    if (s.Detection.Mode != Access.InspectText || s.Detection.Notes is not int n)
                        issues.Add(new(s.Detection.Code, name, s.Detection.Message));
                    else entries.Add(new(name, s.Bytes, s.Sha256, n));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    issues.Add(new("UNREADABLE", name, e.Message));
                }
            }
        }
        if (total == 0) issues.Add(new("EMPTY_ROOT", ".", "未找到 .mgxc 文件。"));
        entries.Sort((a, b) => StringComparer.Ordinal.Compare(a.Path, b.Path));
        return new(entries, issues, total);
    }

    public static IEnumerable<Issue> Compare(IEnumerable<Entry> expected, IEnumerable<Entry> actual)
    {
        var remaining = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in expected)
        {
            if (!remaining.TryAdd(item.Path, item))
                throw new InvalidDataException("基线存在重复路径 " + item.Path);
        }
        foreach (var row in actual)
        {
            if (!paths.Add(row.Path)) yield return new("DUPLICATE_PATH", row.Path, "路径重复或仅大小写不同。");
            if (!hashes.TryAdd(row.Sha256, row.Path))
                yield return new("DUPLICATE_CONTENT", row.Path, hashes[row.Sha256]);
            if (!remaining.Remove(row.Path, out var golden))
            {
                yield return new("EXTRA", row.Path, "基线外的谱面。");
                continue;
            }
            if (row.Bytes != golden.Bytes) yield return new("SIZE", row.Path, $"{golden.Bytes} -> {row.Bytes}");
            if (row.Sha256 != golden.Sha256) yield return new("HASH", row.Path, $"{golden.Sha256} -> {row.Sha256}");
            if (row.Notes != golden.Notes) yield return new("ROWS", row.Path, $"{golden.Notes} -> {row.Notes}");
        }
        foreach (var name in remaining.Keys) yield return new("MISSING", name, "缺失或未通过文本初检。");
    }
}
