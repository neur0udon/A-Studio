using System.Text.Json;

namespace AStudio;

internal sealed partial class DeskPrefs
{
    const string VolumeFile81 = "volume-r81.json";
    internal const double DefaultBgm92 = .15;

    internal (double Bgm, double Hit) LoadVolumes81()
    {
        lock (gate)
        {
            var path = Path.Combine(root, VolumeFile81);
            LabFiles.GuardFile(path);
            if (!File.Exists(path)) return (DefaultBgm92, 1);
            using var stream = Preferences.DeskPin(path);
            return ReadVolumes81(stream);
        }
    }

    static (double Bgm, double Hit) ReadVolumes81(FileStream stream, byte[]? expected = null)
    {
        if (stream.Length is < 1 or >= 256) throw new InvalidDataException("音量设置文件大小异常。");
        var bytes = Preferences.DeskRead(stream);
        if (expected != null && !bytes.AsSpan().SequenceEqual(expected))
            throw new IOException("音量设置写入校验失败。");
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 2 });
        var obj = doc.RootElement;
        if (obj.ValueKind != JsonValueKind.Object || obj.EnumerateObject().Count() != 2)
            throw new InvalidDataException("音量设置格式无效。");
        double Level(string name)
        {
            if (!obj.TryGetProperty(name, out var item) || item.ValueKind != JsonValueKind.Number ||
                !item.TryGetDouble(out double value) || value is not (>= 0 and <= 1))
                throw new InvalidDataException("音量应在 0 到 1 之间。");
            return value;
        }
        return (Level("bgm"), Level("hit"));
    }

    internal void SaveVolumes81(double bgm, double hit)
    {
        if (bgm is not (>= 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(bgm));
        if (hit is not (>= 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(hit));
        lock (gate)
        {
            if (ReadOnly) throw new IOException("设置为只读。");
            if (LoadVolumes81() == (bgm, hit)) return;
            var destination = Path.Combine(root, VolumeFile81);
            var pending = Path.Combine(root, $"pending-volume-r81-{Guid.NewGuid():N}.json");
            LabFiles.GuardFile(pending);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { bgm, hit });
            using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                LabFiles.CheckHandle(file);
                file.Write(bytes);
                file.Flush(true);
            }
            using (var stage = Preferences.DeskPin(pending, true))
            {
                if (ReadVolumes81(stage, bytes) != (bgm, hit))
                    throw new InvalidDataException("音量设置回读异常。");
                LabFiles.CheckHandle(stage);
                LabFiles.GuardFile(destination);
                File.Move(pending, destination, overwrite: true);
            }
            using var committed = Preferences.DeskPin(destination);
            ReadVolumes81(committed, bytes);
        }
    }
}
