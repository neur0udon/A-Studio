using System.Text;

namespace Chuni.Core.Editing;

public enum EditCategory { FixedLength, VariableLength, AddDelete }

public sealed class ChartEditException(string code, string message, Exception? inner = null)
    : InvalidOperationException(message, inner)
{
    public string Code { get; } = code;
}

public sealed record TapPatch(long? Tick = null, int? X = null, int? Width = null, int? Timeline = null);

public sealed record NewTap(long Tick, int X, int Width, int Timeline = 0,
    string? HeightToken = null, int Variation = 0, int? OptionValue = null);

public sealed record CommandRecord(string Name, EditCategory Category, string Detail);

public interface IChartCommand<TState>
{
    CommandRecord Info { get; }
    void Apply(TState state);
    void Revert(TState state);
}

public sealed class CommandHistory<TState>
{
    private readonly List<IChartCommand<TState>> undoStack = [];
    private readonly List<IChartCommand<TState>> redoStack = [];

    public int UndoCount => undoStack.Count;
    public int RedoCount => redoStack.Count;
    public bool CanUndo => undoStack.Count > 0;
    public bool CanRedo => redoStack.Count > 0;
    public IReadOnlyList<CommandRecord> AppliedCommands => undoStack.Select(c => c.Info).ToArray();

    public CommandRecord Execute(IChartCommand<TState> command, TState state)
    {
        command.Apply(state);
        undoStack.Add(command);
        redoStack.Clear();
        return command.Info;
    }

    public CommandRecord Undo(TState state)
    {
        if (undoStack.Count == 0)
            throw new ChartEditException("NOTHING_TO_UNDO", "撤销栈为空。");
        var command = undoStack[^1];
        command.Revert(state);
        undoStack.RemoveAt(undoStack.Count - 1);
        redoStack.Add(command);
        return command.Info;
    }

    public CommandRecord Redo(TState state)
    {
        if (redoStack.Count == 0)
            throw new ChartEditException("NOTHING_TO_REDO", "重做栈为空。");
        var command = redoStack[^1];
        command.Apply(state);
        redoStack.RemoveAt(redoStack.Count - 1);
        undoStack.Add(command);
        return command.Info;
    }
}

internal static class EditValidation
{
    internal static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static byte[] ValidateTitleUtf8(string? title)
    {
        if (title is null)
            throw new ChartEditException("INVALID_TITLE", "标题不能为 null。");
        if (title.AsSpan().IndexOfAny("\0\r\n\t") >= 0)
            throw new ChartEditException("INVALID_TITLE", "标题禁止包含 NUL、回车、换行或制表符。");
        byte[] encoded;
        try { encoded = StrictUtf8.GetBytes(title); }
        catch (EncoderFallbackException ex)
        {
            throw new ChartEditException("INVALID_TITLE", "标题包含无效 Unicode 代理项，拒绝编码。", ex);
        }
        if (encoded.Length > ushort.MaxValue)
            throw new ChartEditException("INVALID_TITLE", $"标题 UTF-8 字节数 {encoded.Length} 超出 MGXC 标量上限 65535。");
        return encoded;
    }

    internal static void ValidateTapGeometry(long tick, int x, int width, long timeline, bool binaryLimits)
    {
        if (tick < 0 || (binaryLimits && tick > uint.MaxValue))
            throw new ChartEditException("INVALID_TAP_PARAM", $"无效 TAP Tick：{tick}。");
        if (x is < 0 or > 15)
            throw new ChartEditException("INVALID_TAP_PARAM", $"兼容模式 TAP 横坐标须在 0..15 内，实际为 {x}。");
        if (width is < 1 or > 16)
            throw new ChartEditException("INVALID_TAP_PARAM", $"兼容模式 TAP 宽度须在 1..16 内，实际为 {width}。");
        if (x + width > 16)
            throw new ChartEditException("INVALID_TAP_PARAM", $"TAP 超出 16 轨范围：x={x}, width={width}。");
        if (timeline < 0 || (binaryLimits && timeline > uint.MaxValue))
            throw new ChartEditException("INVALID_TAP_PARAM", $"无效时间轴编号：{timeline}。");
    }

    internal static void EnsureSafeDestination(string destinationPath, string? protectedSourcePath)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
            throw new ChartEditException("INVALID_PATH", "输出路径不能为空。");
        string fullDest = Path.GetFullPath(destinationPath);
        if (protectedSourcePath is not null &&
            string.Equals(fullDest, Path.GetFullPath(protectedSourcePath), StringComparison.OrdinalIgnoreCase))
        {
            throw new ChartEditException("SOURCE_PROTECTED", "禁止直接覆盖受保护的原谱文件，请写入工作副本。");
        }
    }

    internal static void WriteBytesAtomically(string destinationPath, byte[] bytes)
    {
        string fullPath = Path.GetFullPath(destinationPath);
        string? dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(fullPath, bytes);
    }
}
