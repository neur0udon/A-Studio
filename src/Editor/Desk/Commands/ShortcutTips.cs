using Avalonia.Controls;
using System.Collections.Immutable;

namespace AStudio;

internal static class DeskIdentity {
    internal const string Name="A Studio 110 R9.3.fix6";
}

internal static partial class DeskCommands {
    // Both the mouse and keyboard use the same messages, after command acceptance.
    // Held nudges only commit on key-up, so they have no success message on key-down.
    internal static string? Feedback(string id)=>ButtonId(id) switch {
        "tools.select"=>"右拖呼出轮盘，松手快选。停留 350 ms 展开下一级，移到参数上松手选用。回中心或盘外松手取消。",
        "tools.place"=>"按住 Shift 左击首尾两点，可分别设置中心 X 和键宽的缓动。Flick 先放 A，再选中改向。",
        "tools.width"=>"拖动短键调整宽度。",
        "selection.box"=>"「不创建」下从空白处左拖框选，滚轮可跨屏。Ctrl 左击增减，松开 Ctrl 后左拖已选物件移动。",
        "tools.erase"=>"点选可编辑短键进行擦除。",
        "selection.copy"=>"已复制。右键空白或 Alt + 右键对齐首选键，输入 tick@轨 对齐最早时刻和最左轨。",
        "selection.paste"=>"已粘贴到锚点。",
        "selection.mirror"=>"已左右镜像。",
        "selection.delete"=>"已删除选中物件。",
        "selection.clear"=>"已清除选区。",
        "history.undo"=>"已撤销。",
        "history.redo"=>"已重做。",
        _=>null
    };
}

internal sealed class ShortcutTips {
    readonly List<(Button Control,string Action,string Help)> entries=new();
    ImmutableDictionary<string,Chord?>? last;

    internal void Register(Button button,string id,string help){
        if(id is "keys" or "save" or "export" or "hit-sound" or "density-less" or "density-more"
           ||id.StartsWith("pen-")||id.StartsWith("flow-")||id.StartsWith("stage-"))return;
        ToolTip.SetTip(button,help);
        if(DeskCommands.ButtonId(id) is {} action)entries.Add((button,action,help));
    }
    internal void Update(InputRouter router){
        var keys=router.Keys;
        if(ReferenceEquals(last,keys))return;
        foreach(var (button,action,help) in entries){
            if(!keys.TryGetValue(action,out var chord))continue;
            string text=help+"　·　"+DeskBindingWindow.Format(chord);
            if(!Equals(ToolTip.GetTip(button),text))ToolTip.SetTip(button,text);
        }
        last=keys;
    }
}
