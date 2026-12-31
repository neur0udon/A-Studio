using Chuni.Core.Text;
using System.Globalization;
using System.Text;

namespace Chuni.Core.Editing;

public sealed class MgcfEditor
{
    public sealed class State
    {
        internal State(bool hasBom, List<Row> rows, string defaultEnding)
        {
            HasBom = hasBom;
            Rows = rows;
            DefaultEnding = defaultEnding;
        }
        internal bool HasBom { get; }
        internal List<Row> Rows { get; }
        internal string DefaultEnding { get; }
    }

    private readonly State state;
    private readonly CommandHistory<State> history = new();

    private MgcfEditor(State state) => this.state = state;

    public bool HasBom => state.HasBom;
    public IReadOnlyList<Row> Rows => state.Rows.AsReadOnly();
    public int UndoCount => history.UndoCount;
    public int RedoCount => history.RedoCount;
    public bool CanUndo => history.CanUndo;
    public bool CanRedo => history.CanRedo;
    public IReadOnlyList<CommandRecord> AppliedCommands => history.AppliedCommands;

    public static MgcfEditor Open(ReadOnlySpan<byte> source)
    {
        var doc = MgcfDocument.Parse(source);
        string defaultEnding = doc.Rows.Select(r => r.Ending).FirstOrDefault(e => e.Length > 0) ?? "\n";
        return new(new State(doc.HasBom, [.. doc.Rows], defaultEnding));
    }

    public string GetTitle()
    {
        int rowIndex = FindUniqueTitleRowIndex();
        return state.Rows[rowIndex].Fields[1];
    }

    public IReadOnlyList<int> GetIndependentTapNoteIndices()
    {
        var result = new List<int>();
        var noteRows = CollectNoteRowIndices();
        for (int noteIndex = 0; noteIndex < noteRows.Count; noteIndex++)
        {
            if (IsIndependentTapRow(noteRows[noteIndex])) result.Add(noteIndex);
        }
        return result.AsReadOnly();
    }

    public CommandRecord SetTitle(string newTitle)
    {
        _ = EditValidation.ValidateTitleUtf8(newTitle);
        int rowIndex = FindUniqueTitleRowIndex();
        var oldRow = state.Rows[rowIndex];
        string[] fields = [.. oldRow.Fields];
        fields[1] = newTitle;
        var newRow = new Row(oldRow.Number, oldRow.ByteOffset, oldRow.Section, oldRow.Kind,
            fields, oldRow.Ending, oldRow.Note, oldRow.Timing);
        var info = new CommandRecord("SetTitle", EditCategory.VariableLength,
            $"MGCF0 TITLE: '{oldRow.Fields[1]}' -> '{newTitle}'");
        return history.Execute(new ReplaceRowCommand(rowIndex, oldRow, newRow, info), state);
    }

    public CommandRecord MoveTap(int noteIndex, TapPatch patch)
    {
        if (patch is { Tick: null, X: null, Width: null, Timeline: null })
            throw new ChartEditException("EMPTY_PATCH", "MoveTap 至少需要指定一个待修改字段。");
        int rowIndex = ResolveIndependentTapRowIndex(noteIndex);
        var oldRow = state.Rows[rowIndex];
        var oldNote = oldRow.Note!;
        long tick = patch.Tick ?? oldNote.Tick;
        int x = patch.X ?? oldNote.X;
        int width = patch.Width ?? oldNote.Width;
        int timeline = patch.Timeline ?? oldNote.Timeline;
        EditValidation.ValidateTapGeometry(tick, x, width, timeline, binaryLimits: false);

        string[] fields = [.. oldRow.Fields];
        if (patch.Tick.HasValue) fields[4] = tick.ToString(CultureInfo.InvariantCulture);
        if (patch.X.HasValue) fields[5] = x.ToString(CultureInfo.InvariantCulture);
        if (patch.Width.HasValue) fields[6] = width.ToString(CultureInfo.InvariantCulture);
        if (patch.Timeline.HasValue) fields[8] = timeline.ToString(CultureInfo.InvariantCulture);

        var newNote = oldNote with { Tick = tick, X = x, Width = width, Timeline = timeline };
        var newRow = new Row(oldRow.Number, oldRow.ByteOffset, oldRow.Section, oldRow.Kind,
            fields, oldRow.Ending, newNote, null);
        var info = new CommandRecord("MoveTap", EditCategory.FixedLength,
            $"MGCF0 TAP note#{noteIndex}: tick={tick}, x={x}, w={width}, axis={timeline}");
        return history.Execute(new ReplaceRowCommand(rowIndex, oldRow, newRow, info), state);
    }

    public CommandRecord AddTap(NewTap tap, int? insertAtNoteIndex = null)
    {
        EditValidation.ValidateTapGeometry(tap.Tick, tap.X, tap.Width, tap.Timeline, binaryLimits: false);
        if (tap.Variation < 0)
            throw new ChartEditException("INVALID_TAP_PARAM", $"无效变化编号：{tap.Variation}。");
        string heightToken = tap.HeightToken ?? "8";
        ExactDecimal height;
        try { height = new ExactDecimal(heightToken); }
        catch (FormatException ex)
        {
            throw new ChartEditException("INVALID_TAP_PARAM", $"无效高度字面量：{heightToken}。", ex);
        }

        var noteRows = CollectNoteRowIndices();
        int notesHeaderIndex = FindNotesHeaderIndex();
        int notesZoneEnd = FindNotesZoneEndIndex(notesHeaderIndex);
        int insertRowIndex;
        if (insertAtNoteIndex is null)
        {
            insertRowIndex = noteRows.Count > 0 ? noteRows[^1] + 1 : notesZoneEnd;
        }
        else
        {
            int idx = insertAtNoteIndex.Value;
            if (idx < 0 || idx > noteRows.Count)
                throw new ChartEditException("INVALID_INSERT_POSITION", $"插入位置 {idx} 超出音符范围 0..{noteRows.Count}。");
            if (idx == noteRows.Count)
            {
                insertRowIndex = noteRows.Count > 0 ? noteRows[^1] + 1 : notesZoneEnd;
            }
            else
            {
                insertRowIndex = noteRows[idx];
                if (state.Rows[insertRowIndex].Note is { Depth: > 0 })
                    throw new ChartEditException("INVALID_INSERT_POSITION", "禁止在长音符缩进子节点链内部插入单 TAP。");
            }
        }

        Row? prevBefore = null;
        Row? prevPatched = null;
        string newRowEnding = state.DefaultEnding;
        if (insertRowIndex > 0)
        {
            var prev = state.Rows[insertRowIndex - 1];
            if (prev.Ending.Length == 0)
            {
                prevBefore = prev;
                prevPatched = new Row(prev.Number, prev.ByteOffset, prev.Section, prev.Kind,
                    [.. prev.Fields], state.DefaultEnding, prev.Note, prev.Timing);
                newRowEnding = "";
            }
            else
            {
                newRowEnding = prev.Ending;
            }
        }

        string[] fields = tap.OptionValue is int opt
            ? ["t", "N", "N", "N",
               tap.Tick.ToString(CultureInfo.InvariantCulture),
               tap.X.ToString(CultureInfo.InvariantCulture),
               tap.Width.ToString(CultureInfo.InvariantCulture),
               heightToken,
               tap.Timeline.ToString(CultureInfo.InvariantCulture),
               tap.Variation.ToString(CultureInfo.InvariantCulture),
               opt.ToString(CultureInfo.InvariantCulture)]
            : ["t", "N", "N", "N",
               tap.Tick.ToString(CultureInfo.InvariantCulture),
               tap.X.ToString(CultureInfo.InvariantCulture),
               tap.Width.ToString(CultureInfo.InvariantCulture),
               heightToken,
               tap.Timeline.ToString(CultureInfo.InvariantCulture),
               tap.Variation.ToString(CultureInfo.InvariantCulture)];

        var note = new Note("t", 0, null, "N", "N", "N",
            tap.Tick, tap.X, tap.Width, height, tap.Timeline, tap.Variation, tap.OptionValue);
        var newRow = new Row(0, 0, Section.Notes, RowKind.Note, fields, newRowEnding, note, null);
        var info = new CommandRecord("AddTap", EditCategory.AddDelete,
            $"MGCF0 Add TAP at note#{insertAtNoteIndex ?? noteRows.Count}: tick={tap.Tick}, x={tap.X}, w={tap.Width}, axis={tap.Timeline}");
        return history.Execute(new InsertRowCommand(insertRowIndex, newRow, prevBefore, prevPatched, info), state);
    }

    public CommandRecord DeleteTap(int noteIndex)
    {
        int rowIndex = ResolveIndependentTapRowIndex(noteIndex);
        var oldRow = state.Rows[rowIndex];
        var info = new CommandRecord("DeleteTap", EditCategory.AddDelete,
            $"MGCF0 Delete TAP note#{noteIndex}: tick={oldRow.Note!.Tick}, x={oldRow.Note.X}, w={oldRow.Note.Width}");
        return history.Execute(new DeleteRowCommand(rowIndex, oldRow, info), state);
    }

    public CommandRecord Undo() => history.Undo(state);
    public CommandRecord Redo() => history.Redo(state);

    public byte[] BuildBytes()
    {
        var output = new StringBuilder();
        if (state.HasBom) output.Append('\uFEFF');
        foreach (var row in state.Rows)
        {
            for (int i = 0; i < row.Fields.Count; i++)
            {
                if (i > 0) output.Append('\t');
                output.Append(row.Fields[i]);
            }
            output.Append(row.Ending);
        }
        byte[] bytes = EditValidation.StrictUtf8.GetBytes(output.ToString());
        _ = MgcfDocument.Parse(bytes);
        return bytes;
    }

    public byte[] SaveCopy(string destinationPath, string? protectedSourcePath = null)
    {
        EditValidation.EnsureSafeDestination(destinationPath, protectedSourcePath);
        byte[] bytes = BuildBytes();
        EditValidation.WriteBytesAtomically(destinationPath, bytes);
        return bytes;
    }

    private int FindUniqueTitleRowIndex()
    {
        int found = -1;
        for (int i = 0; i < state.Rows.Count; i++)
        {
            var row = state.Rows[i];
            if (row.Section == Section.Meta && row.Kind == RowKind.Metadata && row.Fields[0] == "TITLE")
            {
                if (found >= 0)
                    throw new ChartEditException("AMBIGUOUS_TITLE", "存在多条 TITLE 记录，拒绝歧义修改。");
                found = i;
            }
        }
        if (found < 0)
            throw new ChartEditException("AMBIGUOUS_TITLE", "META 区未找到 TITLE 记录，拒绝猜测插入。");
        return found;
    }

    private List<int> CollectNoteRowIndices()
    {
        var list = new List<int>();
        for (int i = 0; i < state.Rows.Count; i++)
        {
            if (state.Rows[i].Section == Section.Notes && state.Rows[i].Kind == RowKind.Note)
                list.Add(i);
        }
        return list;
    }

    private int FindNotesHeaderIndex()
    {
        for (int i = 0; i < state.Rows.Count; i++)
        {
            if (state.Rows[i].Kind == RowKind.Section && state.Rows[i].Section == Section.Notes)
                return i;
        }
        throw new ChartEditException("INVALID_STRUCTURE", "缺少 BEGIN NOTES 区段头。");
    }

    private int FindNotesZoneEndIndex(int notesHeaderIndex)
    {
        for (int i = notesHeaderIndex + 1; i < state.Rows.Count; i++)
        {
            if (state.Rows[i].Section != Section.Notes) return i;
        }
        return state.Rows.Count;
    }

    private bool IsIndependentTapRow(int rowIndex)
    {
        var row = state.Rows[rowIndex];
        if (row.Section != Section.Notes || row.Kind != RowKind.Note ||
            row.Note is not { Kind: "t", Depth: 0, LongAttr: "N" })
            return false;
        for (int next = rowIndex + 1; next < state.Rows.Count; next++)
        {
            var r = state.Rows[next];
            if (r.Section != Section.Notes) break;
            if (r.Kind == RowKind.Blank) continue;
            if (r.Kind == RowKind.Note && r.Note is { Depth: > 0 }) return false;
            break;
        }
        return true;
    }

    private int ResolveIndependentTapRowIndex(int noteIndex)
    {
        var noteRows = CollectNoteRowIndices();
        if (noteIndex < 0 || noteIndex >= noteRows.Count)
            throw new ChartEditException("INVALID_TAP_TARGET", $"音符索引 {noteIndex} 超出范围（共 {noteRows.Count} 条）。");
        int rowIndex = noteRows[noteIndex];
        if (!IsIndependentTapRow(rowIndex))
        {
            var n = state.Rows[rowIndex].Note!;
            throw new ChartEditException("INVALID_TAP_TARGET",
                $"音符 #{noteIndex} 不是独立单 TAP（kind={n.Kind}, depth={n.Depth}, longAttr={n.LongAttr}），禁止修改。");
        }
        return rowIndex;
    }

    private sealed class ReplaceRowCommand(int rowIndex, Row before, Row after, CommandRecord info)
        : IChartCommand<State>
    {
        public CommandRecord Info { get; } = info;
        public void Apply(State s) => s.Rows[rowIndex] = after;
        public void Revert(State s) => s.Rows[rowIndex] = before;
    }

    private sealed class InsertRowCommand(int rowIndex, Row inserted, Row? prevBefore, Row? prevPatched, CommandRecord info)
        : IChartCommand<State>
    {
        public CommandRecord Info { get; } = info;
        public void Apply(State s)
        {
            if (prevPatched is not null) s.Rows[rowIndex - 1] = prevPatched;
            s.Rows.Insert(rowIndex, inserted);
        }
        public void Revert(State s)
        {
            s.Rows.RemoveAt(rowIndex);
            if (prevBefore is not null) s.Rows[rowIndex - 1] = prevBefore;
        }
    }

    private sealed class DeleteRowCommand(int rowIndex, Row deleted, CommandRecord info)
        : IChartCommand<State>
    {
        public CommandRecord Info { get; } = info;
        public void Apply(State s) => s.Rows.RemoveAt(rowIndex);
        public void Revert(State s) => s.Rows.Insert(rowIndex, deleted);
    }
}
