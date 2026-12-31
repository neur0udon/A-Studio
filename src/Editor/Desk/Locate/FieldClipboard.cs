using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;

// A local field owns its transfers. No hooks on the OS clipboard, the
// application dispatcher, the chart clipboard or other text controls.
internal sealed class FieldClipboard
{
    enum Operation { Paste, Copy, Cut }
    readonly Window owner;
    readonly TextBox box;
    readonly int limit;
    readonly Action<string> report;
    readonly Action? starting;
    readonly Func<object?>? context;
    readonly Action? finished;
    long serial;
    bool retired;
    internal bool Reading {get;private set;}
    internal Task Completion {get;private set;}=Task.CompletedTask;
    // A failed or superseded paste leaves the old text visible. Do not take
    // it as a fresh command until the field has been edited or reset.
    internal bool NeedsInput {get;private set;}

    internal FieldClipboard(Window owner, TextBox box, int limit, Action<string> report,
        Action? starting=null, Func<object?>? context=null, Action? finished=null)
    {
        if(limit<1)throw new ArgumentOutOfRangeException(nameof(limit));
        this.owner=owner;this.box=box;this.limit=limit;this.report=report;
        this.starting=starting;this.context=context;this.finished=finished;
        box.PastingFromClipboard+=(_,e)=>Start(e,Operation.Paste);
        box.CopyingToClipboard+=(_,e)=>Start(e,Operation.Copy);
        box.CuttingToClipboard+=(_,e)=>Start(e,Operation.Cut);
        box.LostFocus+=(_,_)=>Invalidate();
        box.DetachedFromVisualTree+=(_,_)=>Invalidate();
        owner.Deactivated+=(_,_)=>Invalidate();
        owner.Closing+=(_,_)=>Invalidate();
        owner.Closed+=(_,_)=>{retired=true;Invalidate();};
        box.PropertyChanged+=(_,e)=>{
            if(e.Property==TextBox.TextProperty)Invalidate(true);
            else if(e.Property==TextBox.SelectionStartProperty||e.Property==TextBox.SelectionEndProperty||
                    e.Property==TextBox.CaretIndexProperty||e.Property==TextBox.IsReadOnlyProperty||
                    e.Property==InputElement.IsEnabledProperty||e.Property==Visual.IsVisibleProperty)Invalidate();
        };
    }

    internal void Invalidate(bool fresh=false)
    {
        ++serial;
        Reading=false;
        if(fresh)NeedsInput=false;
    }

    // Field history is separate from the chart undo journal. A silent
    // Text="" alone leaves the earlier document in the TextBox undo stack.
    internal void ClearHistory()
    {
        Invalidate(true);
        if(!box.IsUndoEnabled)return;
        box.SetCurrentValue(TextBox.IsUndoEnabledProperty,false);
        box.SetCurrentValue(TextBox.IsUndoEnabledProperty,true);
    }

    void Start(RoutedEventArgs e,Operation op)
    {
        if(e.Handled)return;
        // Handle before the TextBox async-void default invokes the platform.
        e.Handled=true;
        if(retired||!owner.IsActive||!box.IsEffectivelyEnabled||!box.IsEffectivelyVisible||
           !ReferenceEquals(TopLevel.GetTopLevel(box),owner))return;
        bool writing=op!=Operation.Paste;
        if(op!=Operation.Copy&&box.IsReadOnly)return;
        var selected=box.SelectedText;
        if(writing&&(string.IsNullOrEmpty(selected)||box.PasswordChar!='\0'))return;
        long id=++serial;
        var value=box.Text;
        int a=box.SelectionStart,b=box.SelectionEnd,caret=box.CaretIndex;
        Reading=op==Operation.Paste;
        if(Reading){
            NeedsInput=true;
            starting?.Invoke();
        }
        if(id==serial)Completion=Transfer(op,id,context?.Invoke(),value,selected,a,b,caret);
    }

    async Task Transfer(Operation op,long id,object? stamp,string? original,string? selected,int a,int b,int caret)
    {
        string? text=null,error=null;
        bool paste=op==Operation.Paste;
        try{
            var os=owner.Clipboard;
            if(os==null)error="当前窗口没有可用的系统剪贴板。";
            else if(paste)text=await os.TryGetTextAsync().WaitAsync(TimeSpan.FromSeconds(4));
            else await os.SetTextAsync(selected!).WaitAsync(TimeSpan.FromSeconds(4));
        }
        catch(Exception){
            // Only the platform transfer is guarded. It may fail synchronously,
            // on await, or while enumerating the formats of a foreign data object.
            error=paste?"无法读取系统剪贴板。原文已保留，请重试或直接输入。":
                "无法写入系统剪贴板。选中文字已保留。";
        }
        void Complete(){
            if(id!=serial||retired)return;
            Reading=false;
            if(!owner.IsActive||!box.IsEffectivelyEnabled||!box.IsEffectivelyVisible||
               !ReferenceEquals(TopLevel.GetTopLevel(box),owner)||!Equals(context?.Invoke(),stamp)||
               box.Text!=original||box.CaretIndex!=caret||box.SelectionStart!=a||box.SelectionEnd!=b)return;
            if(error!=null){report(error);return;}
            if(op==Operation.Copy||box.IsReadOnly)return;
            if(paste){
                if(string.IsNullOrEmpty(text)){report("剪贴板没有可用的文本。请重新复制或直接输入。");return;}
                int cap=box.MaxLength>0?Math.Min(limit,box.MaxLength):limit;
                if(text.Length>cap||(original?.Length??0)-Math.Abs(a-b)>cap-text.Length){
                    report($"剪贴板内容过长。此处最多容纳 {cap} 个字符，请缩短后重试。");return;
                }
                foreach(var c in text){
                    if(char.IsControl(c)||c is '\u2028' or '\u2029'){
                        report("剪贴板包含换行或控制字符，请使用单行文本。");return;
                    }
                }
            }
            // SelectedText uses TextBox's own edit/undo path. Cut removes a
            // selection only after a successful write and a current snapshot.
            NeedsInput=false;
            box.SelectedText=paste?text!:"";
            finished?.Invoke();
        }
        if(Dispatcher.UIThread.CheckAccess())Complete();
        else await Dispatcher.UIThread.InvokeAsync(Complete);
    }
}
