using Chuni.Core.Binary;
using Chuni.Core.Text;
using System.Numerics;
using System.Text;

namespace Chuni.Core.Editing;

public sealed class MgxcEditor
{
    public sealed record ChunkSlot(string Tag, bool Known, ReadOnlyMemory<byte> UnknownData);

    public sealed class State
    {
        internal State(uint marker, List<ChunkSlot> chunks, List<Property> metadata,
            List<SegmentMask> masks, List<ChartEvent> events, List<RawNote> notes)
        {
            Marker = marker;
            Chunks = chunks;
            Metadata = metadata;
            Masks = masks;
            Events = events;
            Notes = notes;
        }
        internal uint Marker { get; }
        internal List<ChunkSlot> Chunks { get; }
        internal List<Property> Metadata { get; }
        internal List<SegmentMask> Masks { get; }
        internal List<ChartEvent> Events { get; }
        internal List<RawNote> Notes { get; }
    }

    private readonly State state;
    private readonly CommandHistory<State> history = new();

    private MgxcEditor(State state) => this.state = state;

    public uint Marker => state.Marker;
    public IReadOnlyList<Property> Metadata => state.Metadata.AsReadOnly();
    public IReadOnlyList<SegmentMask> Masks => state.Masks.AsReadOnly();
    public IReadOnlyList<ChartEvent> Events => state.Events.AsReadOnly();
    public IReadOnlyList<RawNote> Notes => state.Notes.AsReadOnly();
    public int UndoCount => history.UndoCount;
    public int RedoCount => history.RedoCount;
    public bool CanUndo => history.CanUndo;
    public bool CanRedo => history.CanRedo;
    public IReadOnlyList<CommandRecord> AppliedCommands => history.AppliedCommands;

    public static MgxcEditor Open(ReadOnlySpan<byte> source)
    {
        var layout = MgxcLayout.Inspect(source);
        if (layout.Marker != 4)
        {
            throw new ChartEditException("WRITE_LOCK_MARKER",
                $"二进制写入仅开放给布局标记 4；当前文件为标记 {layout.Marker}，保持只读拦截。");
        }
        try { _ = layout.ValidateBindings(); }
        catch (InvalidDataException ex)
        {
            throw new ChartEditException("XNS1_BINDING_MISMATCH", ex.Message, ex);
        }

        var slots = new List<ChunkSlot>(layout.Chunks.Count);
        foreach (var c in layout.Chunks)
        {
            slots.Add(new(c.Tag, c.Known, c.Known ? ReadOnlyMemory<byte>.Empty : layout.GetUnknownChunkData(c.Offset)));
        }
        return new(new State(layout.Marker, slots, [.. layout.Metadata],
            [.. layout.Masks], [.. layout.Events], [.. layout.Notes]));
    }

    public string GetTitle()
    {
        int idx = FindUniqueTitlePropertyIndex();
        try { return EditValidation.StrictUtf8.GetString(state.Metadata[idx].Field.Extra.Span); }
        catch (DecoderFallbackException ex)
        {
            throw new ChartEditException("INVALID_TITLE", "原二进制 titl 不是有效 UTF-8。", ex);
        }
    }

    public IReadOnlyList<int> GetIndependentTapRecordIndices()
    {
        var result = new List<int>();
        for (int i = 0; i < state.Notes.Count; i++)
        {
            if (IsIndependentTap(state.Notes[i])) result.Add(i);
        }
        return result.AsReadOnly();
    }

    public CommandRecord SetTitle(string newTitle)
    {
        byte[] encoded = EditValidation.ValidateTitleUtf8(newTitle);
        int propIndex = FindUniqueTitlePropertyIndex();
        var oldProp = state.Metadata[propIndex];
        string oldTitle = EditValidation.StrictUtf8.GetString(oldProp.Field.Extra.Span);
        var newScalar = new Scalar(oldProp.Field.Offset, 4, checked((ushort)encoded.Length), encoded);
        var newProp = oldProp with { Field = newScalar };
        var info = new CommandRecord("SetTitle", EditCategory.VariableLength,
            $"MGXC titl: '{oldTitle}' ({oldProp.Field.Extra.Length}B) -> '{newTitle}' ({encoded.Length}B)");
        return history.Execute(new ReplacePropertyCommand(propIndex, oldProp, newProp, info), state);
    }

    public CommandRecord MoveTap(int recordIndex, TapPatch patch)
    {
        if (patch is { Tick: null, X: null, Width: null, Timeline: null })
            throw new ChartEditException("EMPTY_PATCH", "MoveTap 至少需要指定一个待修改字段。");
        var oldNote = ResolveIndependentTap(recordIndex);
        long tick = patch.Tick ?? oldNote.Tick;
        int x = patch.X ?? oldNote.Byte7;
        int width = patch.Width ?? oldNote.Width;
        long axis = patch.Timeline ?? (long)oldNote.Axis;
        EditValidation.ValidateTapGeometry(tick, x, width, axis, binaryLimits: true);

        var newNote = oldNote with
        {
            Tick = checked((uint)tick),
            Byte7 = checked((byte)x),
            Width = checked((byte)width),
            Axis = checked((uint)axis)
        };
        var info = new CommandRecord("MoveTap", EditCategory.FixedLength,
            $"MGXC TAP rec#{recordIndex}: tick={tick}, x={x}, w={width}, axis={axis}");
        return history.Execute(new ReplaceNoteCommand(recordIndex, oldNote, newNote, info), state);
    }

    public CommandRecord AddTap(NewTap tap, int? insertAtRecordIndex = null)
    {
        EditValidation.ValidateTapGeometry(tap.Tick, tap.X, tap.Width, tap.Timeline, binaryLimits: true);
        if (tap.Variation is < 0 or > byte.MaxValue)
            throw new ChartEditException("INVALID_TAP_PARAM", $"二进制 TAP 变化字段须在 0..255 内，实际为 {tap.Variation}。");
        uint heightWord = ParseBinaryHeightWord(tap.HeightToken);

        int index = insertAtRecordIndex ?? state.Notes.Count;
        if (index < 0 || index > state.Notes.Count)
            throw new ChartEditException("INVALID_INSERT_POSITION", $"插入位置 {index} 超出记录范围 0..{state.Notes.Count}。");
        if (index < state.Notes.Count && state.Notes[index].Phase is >= 2 and <= 5)
            throw new ChartEditException("INVALID_INSERT_POSITION", "禁止在长音符节点链内部插入单 TAP。");

        var note = new RawNote(0, Kind: 1, Phase: 0, Direction: 0, Modifier: 0,
            Variation: (byte)tap.Variation, Byte5: 0, Width: (byte)tap.Width, Byte7: (byte)tap.X,
            HeightWord: heightWord, Tick: (uint)tap.Tick, Axis: (uint)tap.Timeline, Extra: null);
        var info = new CommandRecord("AddTap", EditCategory.AddDelete,
            $"MGXC Add TAP at rec#{index}: tick={tap.Tick}, x={tap.X}, w={tap.Width}, axis={tap.Timeline}");
        return history.Execute(new InsertNoteCommand(index, note, info), state);
    }

    public CommandRecord DeleteTap(int recordIndex)
    {
        var oldNote = ResolveIndependentTap(recordIndex);
        var info = new CommandRecord("DeleteTap", EditCategory.AddDelete,
            $"MGXC Delete TAP rec#{recordIndex}: tick={oldNote.Tick}, x={oldNote.Byte7}, w={oldNote.Width}");
        return history.Execute(new DeleteNoteCommand(recordIndex, oldNote, info), state);
    }

    public CommandRecord Undo() => history.Undo(state);
    public CommandRecord Redo() => history.Redo(state);

    public byte[] BuildBytes()
    {
        if (state.Marker != 4)
            throw new ChartEditException("WRITE_LOCK_MARKER", $"禁止写出非标记 4 容器（marker={state.Marker}）。");

        using var memory = new MemoryStream();
        using var w = new BinaryWriter(memory, Encoding.UTF8, true);
        w.Write("MGXC"u8);
        w.Write(0u);
        w.Write(state.Marker);
        int maskIndex = 0;
        foreach (var chunk in state.Chunks)
        {
            w.Write(Encoding.Latin1.GetBytes(chunk.Tag));
            w.Write(0u);
            long start = memory.Position;
            switch (chunk.Tag)
            {
                case "meta":
                    foreach (var prop in state.Metadata)
                    {
                        w.Write(Encoding.Latin1.GetBytes(prop.Tag));
                        if (prop.Tag != "xns1")
                        {
                            prop.Field.Write(w);
                        }
                        else
                        {
                            var mask = state.Masks[maskIndex++];
                            w.Write((ushort)4);
                            w.Write(checked((ushort)(24 + mask.Bits.Length)));
                            w.Write(mask.Index);
                            w.Write(mask.Start);
                            w.Write(mask.X);
                            w.Write(mask.Width);
                            w.Write(mask.Axis);
                            w.Write(mask.Bits.Length);
                            w.Write(Encoding.ASCII.GetBytes(mask.Bits));
                        }
                    }
                    w.Write(0L);
                    break;
                case "evnt":
                    foreach (var e in state.Events)
                    {
                        w.Write(Encoding.Latin1.GetBytes(e.Tag));
                        foreach (var field in e.Values) field.Write(w);
                        w.Write(0u);
                    }
                    break;
                case "dat2":
                    foreach (var n in state.Notes)
                    {
                        w.Write(n.Kind);
                        w.Write(n.Phase);
                        w.Write(n.Direction);
                        w.Write(n.Modifier);
                        w.Write(n.Variation);
                        w.Write(n.Byte5);
                        w.Write(n.Width);
                        w.Write(n.Byte7);
                        w.Write(n.HeightWord);
                        w.Write(n.Tick);
                        w.Write(n.Axis);
                        if (n.Extra is uint extra) w.Write(extra);
                    }
                    break;
                default:
                    w.Write(chunk.UnknownData.Span);
                    break;
            }
            long end = memory.Position;
            memory.Position = start - 4;
            w.Write(checked((uint)(end - start)));
            memory.Position = end;
        }
        memory.Position = 4;
        w.Write(checked((uint)(memory.Length - 8)));
        byte[] output = memory.ToArray();

        // Mandatory structural & cross-block binding self-verification before returning bytes.
        var verified = MgxcLayout.Inspect(output);
        if (!verified.MatchesRebuild(output))
            throw new ChartEditException("REBUILD_VERIFY_FAILED", "写出结果未能通过结构化二次重组校验。");
        try { _ = verified.ValidateBindings(); }
        catch (InvalidDataException ex)
        {
            throw new ChartEditException("XNS1_BINDING_MISMATCH", "写出后检测到 xns1 跨块绑定异常：" + ex.Message, ex);
        }
        return output;
    }

    public byte[] SaveCopy(string destinationPath, string? protectedSourcePath = null)
    {
        EditValidation.EnsureSafeDestination(destinationPath, protectedSourcePath);
        byte[] bytes = BuildBytes();
        EditValidation.WriteBytesAtomically(destinationPath, bytes);
        return bytes;
    }

    private static bool IsIndependentTap(RawNote n) => n is { Kind: 1, Phase: 0, Extra: null };

    private RawNote ResolveIndependentTap(int recordIndex)
    {
        if (recordIndex < 0 || recordIndex >= state.Notes.Count)
            throw new ChartEditException("INVALID_TAP_TARGET", $"dat2 记录索引 {recordIndex} 超出范围（共 {state.Notes.Count} 条）。");
        var note = state.Notes[recordIndex];
        if (!IsIndependentTap(note))
        {
            throw new ChartEditException("INVALID_TAP_TARGET",
                $"dat2 记录 #{recordIndex} 不是独立单 TAP（kind={note.Kind}, phase={note.Phase}, extra={note.Extra}），禁止修改。");
        }
        return note;
    }

    private int FindUniqueTitlePropertyIndex()
    {
        int found = -1;
        for (int i = 0; i < state.Metadata.Count; i++)
        {
            if (state.Metadata[i].Tag == "titl")
            {
                if (found >= 0)
                    throw new ChartEditException("AMBIGUOUS_TITLE", "meta 区存在多条 titl 属性，拒绝歧义修改。");
                found = i;
            }
        }
        if (found < 0)
            throw new ChartEditException("AMBIGUOUS_TITLE", "meta 区缺少 titl 属性，拒绝猜测插入。");
        if (state.Metadata[found].Field.Type != 4)
            throw new ChartEditException("AMBIGUOUS_TITLE", $"titl 标量类型为 {state.Metadata[found].Field.Type}，与预期类型 4 不符。");
        return found;
    }

    private static uint ParseBinaryHeightWord(string? heightToken)
    {
        if (heightToken is null) return 80u;
        ExactDecimal exact;
        try { exact = new ExactDecimal(heightToken); }
        catch (FormatException ex)
        {
            throw new ChartEditException("INVALID_TAP_PARAM", $"无效高度字面量：{heightToken}。", ex);
        }
        // Binary height word stores height * 10 (e.g., 8 -> 80, 2.5 -> 25). Refuse silent rounding.
        BigInteger scaled;
        if (exact.Scale <= 1)
        {
            scaled = exact.Coefficient * BigInteger.Pow(10, 1 - exact.Scale);
        }
        else
        {
            BigInteger div = BigInteger.Pow(10, exact.Scale - 1);
            scaled = BigInteger.DivRem(exact.Coefficient, div, out BigInteger rem);
            if (!rem.IsZero)
                throw new ChartEditException("INVALID_TAP_PARAM", $"高度 {heightToken} 超出二进制 0.1 步进精度，拒绝静默舍入。");
        }
        if (scaled < 0 || scaled > uint.MaxValue)
            throw new ChartEditException("INVALID_TAP_PARAM", $"高度字面量 {heightToken} 超出二进制范围。");
        return (uint)scaled;
    }

    private sealed class ReplacePropertyCommand(int index, Property before, Property after, CommandRecord info)
        : IChartCommand<State>
    {
        public CommandRecord Info { get; } = info;
        public void Apply(State s) => s.Metadata[index] = after;
        public void Revert(State s) => s.Metadata[index] = before;
    }

    private sealed class ReplaceNoteCommand(int index, RawNote before, RawNote after, CommandRecord info)
        : IChartCommand<State>
    {
        public CommandRecord Info { get; } = info;
        public void Apply(State s) => s.Notes[index] = after;
        public void Revert(State s) => s.Notes[index] = before;
    }

    private sealed class InsertNoteCommand(int index, RawNote inserted, CommandRecord info)
        : IChartCommand<State>
    {
        public CommandRecord Info { get; } = info;
        public void Apply(State s) => s.Notes.Insert(index, inserted);
        public void Revert(State s) => s.Notes.RemoveAt(index);
    }

    private sealed class DeleteNoteCommand(int index, RawNote deleted, CommandRecord info)
        : IChartCommand<State>
    {
        public CommandRecord Info { get; } = info;
        public void Apply(State s) => s.Notes.RemoveAt(index);
        public void Revert(State s) => s.Notes.Insert(index, deleted);
    }
}
