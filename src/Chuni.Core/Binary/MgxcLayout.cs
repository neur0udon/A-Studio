using System.Buffers.Binary;
using System.Text;

namespace Chuni.Core.Binary;

// Inspection only. No patching, file export or version conversion API.
public sealed record Chunk(string Tag, int Offset, int Length, bool Known);
public sealed record Scalar(int Offset, ushort Type, ushort Inline, ReadOnlyMemory<byte> Extra)
{
    public long? Integer => Type switch {
        1 => (short)Inline,
        2 => BinaryPrimitives.ReadInt32LittleEndian(Extra.Span),
        _ => null
    };
    public double? Real => Type == 3 ? BinaryPrimitives.ReadDoubleLittleEndian(Extra.Span) : null;
    internal void Write(BinaryWriter output)
    {
        output.Write(Type); output.Write(Inline); output.Write(Extra.Span);
    }
}
public sealed record Property(string Tag, int Offset, Scalar Field);
public sealed record SegmentMask(int Index, int Start, int X, int Width, int Axis, string Bits);
public sealed record SlidePath(int SlideIndex, int StartRecordIndex, int EndRecordIndex, int SegmentCount, RawNote Root);
public sealed record SlideBinding(SegmentMask Mask, SlidePath Target);
public sealed record ChartEvent(string Tag, int Offset, IReadOnlyList<Scalar> Values);
public sealed record RawNote(int Offset, byte Kind, byte Phase, byte Direction, byte Modifier, byte Variation,
    byte Byte5, byte Width, byte Byte7, uint HeightWord, uint Tick, uint Axis, uint? Extra)
{
    public int Size => Extra is null ? 20 : 24;
}

public sealed class MgxcLayout
{
    private readonly List<Chunk> chunks = [];
    private readonly List<Property> metadata = [];
    private readonly List<ChartEvent> events = [];
    private readonly List<RawNote> notes = [];
    private readonly List<SegmentMask> masks = [];
    private readonly Dictionary<int, byte[]> unknown = [];
    public uint Marker { get; }
    public IReadOnlyList<Chunk> Chunks => chunks.AsReadOnly();
    public IReadOnlyList<Property> Metadata => metadata.AsReadOnly();
    public IReadOnlyList<ChartEvent> Events => events.AsReadOnly();
    public IReadOnlyList<RawNote> Notes => notes.AsReadOnly();
    public IReadOnlyList<SegmentMask> Masks => masks.AsReadOnly();
    internal ReadOnlyMemory<byte> GetUnknownChunkData(int originalOffset) => unknown[originalOffset];

    public IReadOnlyList<SlidePath> GetSlidePaths()
    {
        var paths = new List<SlidePath>();
        int i = 0;
        while (i < notes.Count)
        {
            var note = notes[i];
            if (note.Kind != 6) { i++; continue; }
            if (note.Phase != 1)
                throw new InvalidDataException($"dat2 记录 #{i} 发现无起点的 SLIDE 节点（phase={note.Phase}）。");
            int j = i + 1;
            while (j < notes.Count && notes[j].Kind == 6 && notes[j].Phase != 1)
            {
                if (notes[j].Phase == 5) break;
                j++;
            }
            if (j >= notes.Count || notes[j].Kind != 6 || notes[j].Phase != 5)
                throw new InvalidDataException($"dat2 记录 #{i} 的 SLIDE 缺少终点节点。");
            paths.Add(new(paths.Count, i, j, j - i, note));
            i = j + 1;
        }
        return paths.AsReadOnly();
    }

    public IReadOnlyList<SlideBinding> ValidateBindings()
    {
        var paths = GetSlidePaths();
        if (masks.Count == 0) return Array.Empty<SlideBinding>();
        if (Marker != 4)
            throw new InvalidDataException($"布局标记 {Marker} 含未采样的 xns1 掩码，拒绝绑定。");
        var used = new HashSet<int>();
        var bindings = new List<SlideBinding>(masks.Count);
        foreach (var mask in masks)
        {
            if (mask.Index < 0 || mask.Index >= paths.Count)
                throw new InvalidDataException($"xns1 索引 {mask.Index} 越界（共 {paths.Count} 条 SLIDE）。");
            if (!used.Add(mask.Index))
                throw new InvalidDataException($"xns1 重复绑定同一 SLIDE 索引 {mask.Index}。");
            var path = paths[mask.Index];
            var root = path.Root;
            if ((long)root.Tick != mask.Start || root.Byte7 != mask.X || root.Width != mask.Width ||
                (long)root.Axis != mask.Axis || path.SegmentCount != mask.Bits.Length)
            {
                throw new InvalidDataException(
                    $"xns1[{mask.Index}] 六元组不匹配：mask=({mask.Index},{mask.Start},{mask.X},{mask.Width},{mask.Axis},len={mask.Bits.Length})，" +
                    $"slide=({path.SlideIndex},{root.Tick},{root.Byte7},{root.Width},{root.Axis},seg={path.SegmentCount})。");
            }
            bindings.Add(new(mask, path));
        }
        return bindings.AsReadOnly();
    }

    public bool TryValidateBindings(out IReadOnlyList<SlideBinding> bindings, out string? error)
    {
        try
        {
            bindings = ValidateBindings();
            error = null;
            return true;
        }
        catch (InvalidDataException ex)
        {
            bindings = Array.Empty<SlideBinding>();
            error = ex.Message;
            return false;
        }
    }

    private MgxcLayout(uint marker) => Marker = marker;

    public static MgxcLayout Inspect(ReadOnlySpan<byte> file)
    {
        var src = new Cursor(file, 0);
        if (src.Tag() != "MGXC") throw src.Error("缺少 MGXC 标记");
        int length = src.Length32();
        if (length != src.Left) throw src.Error("容器长度不符");
        uint marker = src.U32();
        if (marker is not (2 or 4)) throw src.Error($"未采样的布局标记 {marker}");
        var result = new MgxcLayout(marker);
        var seen = new HashSet<string>();
        while (src.Left > 0)
        {
            int offset = src.Position;
            var tag = src.Tag();
            int size = src.Length32();
            var body = src.Take(size);
            bool known = tag is "meta" or "evnt" or "dat2";
            if (known && !seen.Add(tag)) throw src.Error($"重复的主块 {tag}");
            if (result.chunks.Count >= 65536) throw src.Error("超过块数上限");
            result.chunks.Add(new(tag, offset, size, known));
            var reader = new Cursor(body, offset + 8);
            switch (tag)
            {
                case "meta": result.ReadMeta(ref reader); break;
                case "evnt": result.ReadEvents(ref reader); break;
                case "dat2": result.ReadNotes(ref reader); break;
                default: result.unknown.Add(offset, reader.Take(reader.Left).ToArray()); break;
            }
            if (reader.Left != 0) throw reader.Error("块存在未消费尾部");
        }
        if (seen.Count != 3) throw src.Error("未找到全部已知主块");
        return result;
    }

    private void ReadMeta(ref Cursor src)
    {
        while (src.Left > 0)
        {
            if (metadata.Count >= 65536) throw src.Error("元信息超出初检上限");
            int offset = src.Position;
            string tag = src.Tag();
            if (tag == "\0\0\0\0")
            {
                if (src.U32() != 0 || src.Left != 0) throw src.Error("meta 尾部与样本不一致");
                return;
            }
            var field = src.Scalar();
            metadata.Add(new(tag, offset, field));
            if (tag != "xns1") continue;
            if (field.Type != 4) throw src.Error("xns1 类型未知");
            var mask = new Cursor(field.Extra.Span, offset + 8);
            int index = mask.I32(), start = mask.I32(), x = mask.I32(), width = mask.I32(), axis = mask.I32();
            int count = mask.Length32();
            var bits = mask.Take(count);
            if (mask.Left != 0 || bits.IsEmpty || bits.ContainsAnyExcept((byte)'0', (byte)'1'))
                throw mask.Error("xns1 段数或标记异常");
            masks.Add(new(index, start, x, width, axis, Encoding.ASCII.GetString(bits)));
        }
        throw src.Error("meta 缺少终止标记");
    }

    private void ReadEvents(ref Cursor src)
    {
        while (src.Left != 0)
        {
            if (events.Count >= 500000) throw src.Error("事件过多");
            int offset = src.Position;
            string tag = src.Tag();
            var fields = new List<Scalar>();
            while (src.Peek32() != 0)
            {
                if (fields.Count >= 32) throw src.Error("事件字段超出初检上限");
                fields.Add(src.Scalar());
            }
            src.U32();
            bool ok = tag switch {
                "beat" => fields is [{Integer: not null}, {Integer: not null}, {Integer: not null}],
                "bpm " or "smod" => fields is [{Integer: not null}, {Type: 3}],
                "til " => fields is [{Integer: not null}, {Integer: not null}, {Type: 3}],
                _ => false
            };
            if (fields.Any(f => f.Real is double value && !double.IsFinite(value)))
                throw src.Error("事件包含非有限数值");
            if (!ok) throw src.Error($"未验证事件或参数模式 {tag}");
            events.Add(new(tag, offset, fields.AsReadOnly()));
        }
    }

    private void ReadNotes(ref Cursor src)
    {
        while (src.Left != 0)
        {
            if (notes.Count >= 1000000) throw src.Error("记录过多");
            int offset = src.Position;
            var bytes = src.Take(8);
            if (bytes[0] is < 1 or > 10 || bytes[1] is > 5)
                throw src.Error("未验证 dat2 记录头");
            uint height = src.U32(), tick = src.U32(), axis = src.U32();
            // Empirical: only 0A 01 has a trailing word in both observed layouts.
            uint? extra = bytes[0] == 10 && bytes[1] == 1 ? src.U32() : null;
            notes.Add(new(offset, bytes[0], bytes[1], bytes[2], bytes[3], bytes[4],
                bytes[5], bytes[6], bytes[7], height, tick, axis, extra));
        }
    }

    // Re-encode structured fields to a private buffer and recompute both levels of sizes.
    // Only return equality. A matching buffer must never imply that edits are safe.
    public bool MatchesRebuild(ReadOnlySpan<byte> original)
    {
        using var memory = new MemoryStream();
        using var w = new BinaryWriter(memory, Encoding.UTF8, true);
        w.Write("MGXC"u8); w.Write(0); w.Write(Marker);
        int maskIndex = 0;
        foreach (var chunk in chunks)
        {
            if (memory.Position != chunk.Offset) return false;
            w.Write(Encoding.Latin1.GetBytes(chunk.Tag)); w.Write(0);
            long start = memory.Position;
            switch (chunk.Tag)
            {
                case "meta":
                    foreach (var prop in metadata)
                    {
                        w.Write(Encoding.Latin1.GetBytes(prop.Tag));
                        if (prop.Tag != "xns1") prop.Field.Write(w);
                        else
                        {
                            var mask = masks[maskIndex++];
                            w.Write((ushort)4); w.Write(checked((ushort)(24 + mask.Bits.Length)));
                            w.Write(mask.Index); w.Write(mask.Start); w.Write(mask.X); w.Write(mask.Width);
                            w.Write(mask.Axis); w.Write(mask.Bits.Length); w.Write(Encoding.ASCII.GetBytes(mask.Bits));
                        }
                    }
                    w.Write(0L);
                    break;
                case "evnt":
                    foreach (var e in events)
                    {
                        w.Write(Encoding.Latin1.GetBytes(e.Tag));
                        foreach (var field in e.Values) field.Write(w);
                        w.Write(0);
                    }
                    break;
                case "dat2":
                    foreach (var n in notes)
                    {
                        w.Write(n.Kind); w.Write(n.Phase); w.Write(n.Direction); w.Write(n.Modifier);
                        w.Write(n.Variation); w.Write(n.Byte5); w.Write(n.Width); w.Write(n.Byte7);
                        w.Write(n.HeightWord); w.Write(n.Tick); w.Write(n.Axis);
                        if (n.Extra is uint value) w.Write(value);
                    }
                    break;
                default: w.Write(unknown[chunk.Offset]); break;
            }
            long end = memory.Position;
            if (end - start != chunk.Length) return false;
            memory.Position = start-4; w.Write(checked((uint)(end-start))); memory.Position = end;
        }
        memory.Position = 4; w.Write(checked((uint)(memory.Length-8)));
        return original.SequenceEqual(memory.GetBuffer().AsSpan(0, checked((int)memory.Length)));
    }

    private ref struct Cursor(ReadOnlySpan<byte> bytes, int offset)
    {
        private ReadOnlySpan<byte> data = bytes;
        public int Position { get; private set; } = offset;
        public readonly int Left => data.Length;
        public readonly InvalidDataException Error(string message) => new($"MGXC @0x{Position:X} {message}");
        private readonly ReadOnlySpan<byte> Peek(int n)
        {
            if (n < 0 || n > Left) throw Error($"长度越界，需 {n}，剩余 {Left}");
            return data[..n];
        }
        public ReadOnlySpan<byte> Take(int n)
        {
            var slice = Peek(n); data = data[n..]; Position += n;
            return slice;
        }
        public string Tag() => Encoding.Latin1.GetString(Take(4));
        public uint Peek32() => BinaryPrimitives.ReadUInt32LittleEndian(Peek(4));
        public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        public int I32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        public int Length32()
        {
            uint count = U32();
            if (count > int.MaxValue) throw Error("长度超出内存范围");
            return (int)count;
        }
        public Scalar Scalar()
        {
            int start = Position;
            ushort type = BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
            ushort inline = BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
            int length = type switch {
                1 => 0, 2 => 4, 3 => 8, 4 => inline,
                _ => throw Error($"未知标量类型 {type}")
            };
            return new(start, type, inline, Take(length).ToArray());
        }
    }
}
