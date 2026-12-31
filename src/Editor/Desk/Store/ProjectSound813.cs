using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace AStudio;

// The sheet owns a small mutable binding. Audio objects are immutable and shared
// by content. The displayed song name never becomes a directory or a cache key.
internal static class ProjectSound813
{
    internal sealed record State(int OffsetMs, string? Song, string? AudioHash);
    sealed record Binding(int Version, string Track, string Source, State Sound, string Digest);
    static readonly State Empty = new(0, null, null);
    static readonly object StateGate = new(), CacheGate = new();
    static readonly JsonSerializerOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 4 };
    const int MaxAudio = 256 * 1024 * 1024, MaxBinding = 4096;
    const FileAttributes Unsafe = FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device;

    static bool Hash(string? s) => s is { Length: 64 } && s.AsSpan().IndexOfAnyExcept("0123456789abcdef") < 0;

    static string BindingName(string track, string sourceHash)
    {
        if (string.IsNullOrEmpty(track) || track.Length > 64 ||
            track.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')) || !Hash(sourceHash))
            throw new InvalidDataException("音频绑定缺少有效的谱面编号或来源摘要。");
        return LabFiles.Digest(Encoding.UTF8.GetBytes(track + "\n" + sourceHash)) + ".json";
    }

    static void Offset(int ms)
    {
        if (ms is < -3600000 or > 3600000) throw new InvalidDataException("Offset 超出正负 3600000 毫秒。");
    }

    static bool DeviceName(string part)
    {
        var stem = part.Split('.', 2)[0].TrimEnd().ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            stem.Length == 4 && (stem[..3] is "COM" or "LPT") && "0123456789¹²³".Contains(stem[3]);
    }

    internal static string Extension(string? song)
    {
        if (string.IsNullOrWhiteSpace(song) || song.Length > 255 || Path.GetFileName(song) != song ||
            song.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || DeviceName(song) ||
            string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(song)))
            throw new InvalidDataException("音频名称须为单个文件名。");
        for (int i = 0; i < song.Length; i++)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(song, i) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate)
                throw new InvalidDataException("音频名称含无效字符。");
            if (char.IsHighSurrogate(song[i])) i++;
        }
        string ext = Path.GetExtension(song).ToLowerInvariant();
        if (ext is not (".wav" or ".mp3")) throw new InvalidDataException("仅支持 WAV 和 MP3 音频。");
        return ext;
    }

    static void Validate(State state)
    {
        if (state == null || (state.Song == null) != (state.AudioHash == null) ||
            state.AudioHash != null && !Hash(state.AudioHash))
            throw new InvalidDataException("音频名称和内容摘要不匹配。");
        Offset(state.OffsetMs);
        if (state.Song != null) Extension(state.Song);
    }

    // Test existence without treating unreadable paths, directories or links as missing files.
    static bool Exists(string path, bool folder = false)
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        if ((attributes & Unsafe) != 0 || ((attributes & FileAttributes.Directory) != 0) != folder)
            throw new IOException("音频路径包含链接、离线文件或异常目录。");
        return true;
    }

    sealed class Pins : IDisposable
    {
        readonly List<SafeFileHandle> handles = new();
        internal string? Folder(bool audio, bool create)
        {
            string folder = DeskExports.PinDirectory(DeskProgram.Data, handles);
            foreach (string child in audio ? new[] { "project-sound", "audio" } : new[] { "project-sound" })
            {
                string next = Path.Combine(folder, child);
                if (!Exists(next, true))
                {
                    if (!create) return null;
                    DeskProgram.Child(folder, child);
                }
                folder = DeskExports.PinDirectory(next, handles);
            }
            return folder;
        }
        public void Dispose()
        {
            for (int i = handles.Count - 1; i >= 0; i--) handles[i].Dispose();
        }
    }

    static FileStream Open(string path)
    {
        LabFiles.GuardFile(path);
        if (!Exists(path)) throw new FileNotFoundException("未找到工程音频或绑定文件。");
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try { LabFiles.CheckHandle(file); return file; }
        catch { file.Dispose(); throw; }
    }

    static byte[] Encode(Binding value)
    {
        string digest = LabFiles.Digest(JsonSerializer.SerializeToUtf8Bytes(value with { Digest = "" }));
        return JsonSerializer.SerializeToUtf8Bytes(value with { Digest = digest });
    }

    static State? Load(string path, string track, string sourceHash)
    {
        if (!Exists(path)) return null;
        using var file = Open(path);
        if (file.Length is < 1 or > MaxBinding) throw new InvalidDataException("音频绑定文件大小异常。");
        var bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        Binding? item;
        try { item = JsonSerializer.Deserialize<Binding>(bytes, Strict); }
        catch (JsonException e) { throw new InvalidDataException("音频绑定格式无效。", e); }
        if (item == null || item.Version != 1 || item.Track != track || item.Source != sourceHash ||
            !bytes.AsSpan().SequenceEqual(Encode(item)))
            throw new InvalidDataException("音频绑定与谱面来源或校验记录不符。");
        Validate(item.Sound);
        return item.Sound;
    }

    internal static State Read(string track, string sourceHash)
    {
        TryRead(track, sourceHash, out var state);
        return state;
    }

    // A persisted zero is an explicit override of an imported chart's native Offset.
    internal static bool TryRead(string track, string sourceHash, out State state)
    {
        string name = BindingName(track, sourceHash);
        lock (StateGate)
        {
            using var pins = new Pins();
            var root = pins.Folder(false, false);
            var stored = root == null ? null : Load(Path.Combine(root, name), track, sourceHash);
            state = stored ?? Empty;
            return stored != null;
        }
    }

    internal static void Save(string track, string sourceHash, State state)
    {
        string name = BindingName(track, sourceHash);
        Validate(state);
        lock (StateGate)
        {
            using var pins = new Pins();
            var root = pins.Folder(false, true)!;
            string destination = Path.Combine(root, name);
            var old = Load(destination, track, sourceHash);
            if (state == old) return;
            // Keep the cache object pinned across the metadata commit. Offset edits
            // need no repeated full-song scan. AudioPath verifies bytes before use.
            using var song = state.Song == null ? null : Open(CachePath(pins, state, false));
            if (song != null) CheckAudio(song, Extension(state.Song));
            var bytes = Encode(new Binding(1, track, sourceHash, state, ""));
            using var input = new MemoryStream(bytes, writable: false);
            Publish(input, destination, LabFiles.Digest(bytes), replace: true);
            if (Load(destination, track, sourceHash) != state) throw new IOException("音频绑定回读失败。");
        }
    }

    static string CachePath(Pins pins, State state, bool create)
    {
        string ext = Extension(state.Song);
        if (!Hash(state.AudioHash)) throw new InvalidDataException("缺少音频内容摘要。");
        string root = pins.Folder(true, create) ?? throw new FileNotFoundException("缺少工程音频缓存。");
        return Path.Combine(root, state.AudioHash + ext);
    }

    internal static string AudioPath(State state)
    {
        Validate(state);
        using var pins = new Pins();
        string path = CachePath(pins, state, false);
        using var file = Open(path);
        CheckAudio(file, Extension(state.Song));
        if (Digest(file) != state.AudioHash) throw new InvalidDataException("缓存音频内容已变化，请重新选择音频。");
        LabFiles.CheckHandle(file);
        return path;
    }

    // Reject truncated containers before caching. Media Foundation handles codec support.
    internal static void CheckAudio(Stream input, string ext)
    {
        if (input.Length is < 12 or > MaxAudio) throw new InvalidDataException("音频文件过短或超过 256 MiB。");
        Span<byte> header = stackalloc byte[12];
        input.Position = 0;
        input.ReadExactly(header);
        if (ext == ".wav" ? !Wave(input, header) : !Mp3(input, header))
            throw new InvalidDataException("音频文件头损坏或扩展名不匹配。");
    }

    static bool Wave(Stream input, ReadOnlySpan<byte> header)
    {
        long end = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) + 8L;
        if (!header.StartsWith("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8) || end > input.Length) return false;
        Span<byte> chunk = stackalloc byte[8];
        bool format = false, data = false;
        for (int n = 0; n < 4096 && input.Position + 8 <= end; n++)
        {
            input.ReadExactly(chunk);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            if (input.Position + size > end) return false;
            if (chunk.StartsWith("fmt "u8)) format = size >= 16;
            if (chunk.StartsWith("data"u8)) data = size > 0;
            if (format && data) return true;
            input.Position += size + (size & 1);
        }
        return false;
    }

    static bool Mp3(Stream input, Span<byte> header)
    {
        // ID3v2 lengths contain seven bits per byte and exclude the tag header.
        long pos = 0;
        for (int n = 0; n < 4 && header.StartsWith("ID3"u8); n++)
        {
            if (header[3] is < 2 or > 4) return false;
            int size = 0;
            foreach (byte b in header[6..10])
            {
                if (b >= 128) return false;
                size = (size << 7) | b;
            }
            pos += 10L + size + (header[3] == 4 && (header[5] & 16) != 0 ? 10 : 0);
            if (pos + header.Length > input.Length) return false;
            input.Position = pos;
            input.ReadExactly(header);
        }
        return pos + 24 <= input.Length && header[0] == 255 && (header[1] & 0xE6) == 0xE2 &&
            (header[1] & 0x18) != 0x08 && (header[2] & 0xF0) != 0xF0 && (header[2] & 0x0C) != 0x0C;
    }

    static string Digest(Stream stream)
    {
        stream.Position = 0;
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    // Only a fully flushed, verified sibling may become visible at the final name.
    static void Publish(Stream input, string destination, string expected, bool replace)
    {
        LabFiles.GuardFile(destination);
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, $"pending-{Guid.NewGuid():N}.part");
        LabFiles.GuardFile(temp);
        using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Delete);
        LabFiles.CheckHandle(output);
        try
        {
            input.Position = 0;
            input.CopyTo(output);
            output.Flush(true);
            if (output.Length != input.Length || Digest(output) != expected)
                throw new IOException("工程音频或绑定写入校验失败。");
            LabFiles.CheckHandle(output);
            LabFiles.GuardFile(destination);
            File.Move(temp, destination, overwrite: replace);
        }
        catch
        {
            // The temporary file was created exclusively by this call. Never clean up
            // the destination, other pending files or the user's chosen source.
            try { LabFiles.CheckHandle(output); File.Delete(temp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    static State Cache(Stream input, string song, int offsetMs, string? measuredHash = null,
                       CancellationToken token = default)
    {
        Offset(offsetMs);
        CheckAudio(input, Extension(song));
        string hash = Digest(input);
        token.ThrowIfCancellationRequested();
        if (measuredHash != null && measuredHash != hash)
            throw new InvalidDataException("分析后音频文件已发生变化，请重新选择音频。");
        var state = new State(offsetMs, song, hash);
        lock (CacheGate)
        {
            using var pins = new Pins();
            string path = CachePath(pins, state, true);
            if (Exists(path))
            {
                using var old = Open(path);
                if (old.Length != input.Length || Digest(old) != hash)
                    throw new InvalidDataException("已有同名缓存内容不符，已保留原文件。");
            }
            else Publish(input, path, hash, replace: false);
        }
        return state;
    }

    internal static State CacheBytes(byte[] bytes, string song, int offsetMs)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        using var input = new MemoryStream(bytes, writable: false);
        return Cache(input, song, offsetMs);
    }

    // LabFiles.CheckHandle only accepts paths inside the workbench. Check a file
    // chosen outside it against its actual local handle before reading any bytes.
    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder name, uint size, uint flags);
    [StructLayout(LayoutKind.Explicit, Size = 52)]
    struct LocalInfo
    {
        [FieldOffset(0)] public FileAttributes Attributes;
        [FieldOffset(40)] public uint Links;
    }
    [DllImport("kernel32.dll", ExactSpelling = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file, out LocalInfo info);

    internal static State CacheFile(string path, int offsetMs) => CacheLocal(path, offsetMs, null);

    // Keep the checked file open through decode and caching. A new project must
    // bind exactly the bytes it can play, even if the original is replaced later.
    internal static State CacheLocal(string path, int offsetMs, Action<string>? beforeCache)
    {
        Offset(offsetMs);
        return WithLocal(path, (file, full, song) => {
            beforeCache?.Invoke(full);
            return Cache(file, song, offsetMs);
        });
    }

    // Selecting a song only reads it. Pin the checked bytes through decoding,
    // then release the file while the user edits the proposed timing.
    internal static (T Audio, string Hash) InspectLocal<T>(string path, Func<string,T> decode, CancellationToken token) =>
        WithLocal(path, (file, full, song) => {
            CheckAudio(file, Extension(song));
            string digest = Digest(file);
            token.ThrowIfCancellationRequested();
            return (decode(full), digest);
        });

    internal static State CacheInspected(string path, int offsetMs, string hash, CancellationToken token) =>
        WithLocal(path, (file, _, song) => Cache(file, song, offsetMs, hash, token));

    static T WithLocal<T>(string path, Func<FileStream,string,string,T> use)
    {
        const string problem = "请选择本地磁盘上的普通 WAV 或 MP3 文件。";
        if (string.IsNullOrWhiteSpace(path) || path.Length < 4 || !char.IsAsciiLetter(path[0]) ||
            path[1] != ':' || path[2] is not ('\\' or '/') || path.AsSpan(2).Contains(':'))
            throw new InvalidDataException(problem);
        string full = Path.GetFullPath(path);
        if (full != path.Replace('/', '\\') || new DriveInfo(full[..3]).DriveType is not
            (DriveType.Fixed or DriveType.Removable or DriveType.Ram)) throw new InvalidDataException(problem);
        string song = Path.GetFileName(full);
        Extension(song);
        string current = full[..3];
        foreach (string part in full[3..].Split('\\'))
        {
            if (part.Length == 0 || part.TrimEnd(' ', '.') != part || DeviceName(part)) throw new InvalidDataException(problem);
            current = Path.Combine(current, part);
            if (!Exists(current, current != full)) throw new FileNotFoundException("找不到所选本地音频。");
        }
        using var file = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read);
        var h = file.SafeFileHandle;
        var actual = new StringBuilder(32768);
        uint n = GetFinalPathNameByHandleW(h, actual, (uint)actual.Capacity, 0);
        if (n == 0 || n >= actual.Capacity || !string.Equals(actual.ToString(), @"\\?\" + full, StringComparison.OrdinalIgnoreCase) ||
            !GetFileInformationByHandle(h, out var info) || info.Links != 1 ||
            (info.Attributes & (Unsafe | FileAttributes.Directory)) != 0)
            throw new InvalidDataException(problem);
        return use(file, full, song);
    }
}
