using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AStudio;

internal sealed partial class DeskSession
{
    // A partial command has no authority to move, stamp or paste. Keep the
    // navigation origin so the user can correct a relative command in place.
    internal bool EnteringPoint { get; private set; }
    internal bool HasLanding=>landing is {} p&&p.Key==Doc.View.Key;
    internal event Action? ClearCommand;
    internal event Action? ChangedDocument;
    internal long? NavigationTick => Viewing is { } g ? (g.Last ? g.Hint.LastTick : g.Hint.Tick) : Location;
    internal void BeginEntry()
    {
        if(!EnteringPoint && Location is long previous) LocatedAt(previous);
        EnteringPoint=true;
        pin=null;
        Cursor=null;
        Router.ClearAnchor();
    }
    internal void FinishEntry(bool clear)
    {
        EnteringPoint=false;
        if(clear)ClearCommand?.Invoke();
    }

    // A guide is reversible until a navigation action succeeds. Use its
    // visible endpoint and retire the old destination only on success.
    internal void UseGuideTick(long tick)
    {
        EndViewing(false);
        ReleaseAnchor();
        Cursor=null;
        Router.ClearAnchor();
        LocatedAt(tick);
    }

    // Project the original right-click target, not each preceding rounding.
    // An entered target may intentionally lie between snap lines.
    long? rightOrigin;
    internal ChartPoint? ProjectPin(int grid)
    {
        if(grid==Divisions || Pin is not { } p || TypedPaste!=null)return null;
        return new ChartPoint(Doc.Snap(rightOrigin??p.Tick,grid),p.Lane);
    }
    internal void SetGridPin(ChartPoint next)
    {
        Router.Anchor(next);
        Cursor=next;
        SetPin(next,false);
    }
}

internal sealed partial class DesktopWindow
{
    readonly TextBlock anchorHint=Label("",12,Mint);
    bool clearingCommand;
    FieldClipboard locationIO=null!;
    bool TargetPanel=>patternBar?.IsVisible==true &&
        !patternSpec.RestoreDirections&&(patternSpec.Destination!=null || patternSpec.Mode==TimingMode.Transfer);
    bool WaitingForPoint=>TargetPanel && session.EnteringPoint;
    const string EnterToConfirm="输入 tick@轨道 后按回车，或在画布用 Alt + 右键指定新目标。";

    bool BlankCommand=>string.IsNullOrWhiteSpace(locationText.Text);
    const string EmptyPrompt="请先输入 tick 或 tick@轨道，也可以在画布用 Alt + 右键指定目标。";
    string EntryHelp=>locationIO.Reading?"正在读取剪贴板，请稍后再定位。":
        locationIO.NeedsInput?"请重新粘贴或直接输入。":BlankCommand?EmptyPrompt:EnterToConfirm;
    string EditStatus=>locationIO.Reading?"正在读取剪贴板 · 原目标已解除。":
        locationIO.NeedsInput?"请重新粘贴或直接输入。":BlankCommand?"定位框为空 · "+EmptyPrompt:
        "正在编辑定位命令 · 回车确认后才会定位。";

    void ObserveCommand()
    {
        locationIO=new FieldClipboard(this,locationText,64,
            error=>Update(error,true),BeginCommand,()=>session.Doc.View,
            ()=>Update(BlankCommand?EditStatus:"定位输入已更新 · 请按回车确认，尚未改变谱面。",BlankCommand));
        session.ChangedDocument+=locationIO.ClearHistory;
        session.ClearCommand+=()=>{
            locationIO.Invalidate(true);
            clearingCommand=true;
            try{locationText.Text="";}
            finally{clearingCommand=false;}
        };
        // Observe the synchronous property, not a delayed text notification.
        // A click on Apply can be the very next routed event.
        locationText.PropertyChanged+=(_,change)=>{
            if(change.Property==TextBox.TextProperty&&!clearingCommand&&!closed)BeginCommand();
        };
    }
    void BeginCommand()
    {
        session.BeginEntry();
        if(!session.StorageFault){
            string pending=EditStatus;
            status.Text=pending;status.Foreground=Amber;ToolTip.SetTip(status,pending);
        }
        if(TargetPanel){
            owner?.DiscardPattern();
            shownPattern=null;viewingEnd=null;canRelocate=false;
            previewStatus.Text="旧目标已解除。"+EntryHelp;
            previewStatus.Foreground=Amber;
            ToolTip.SetTip(previewStatus,previewStatus.Text);
            moveTarget.Text="移动选区　·　等待新目标";
        }
        Redraw();
    }

    Located ReadCommand(long? origin)
    {
        if(locationIO.NeedsInput)
            throw new ChartEditException("PENDING",locationIO.Reading?
                "正在读取剪贴板，请稍后再定位。":"剪贴板内容尚未写入，请先重新粘贴或直接编辑定位框。");
        try{return Located.Parse(locationText.Text,origin);}
        catch(ChartEditException){
            if(!session.EnteringPoint)BeginCommand();
            throw;
        }
    }

    Control WithAnchorHint(StackPanel row)
    {
        ObserveCommand();
        // Keep the input and buttons at their normal size on a regular desk.
        // At the minimum 900px width the status may use a second line.
        var band=new WrapPanel{Orientation=Orientation.Horizontal};
        band.Children.Add(row);
        anchorHint.Margin=new Thickness(10,0,0,0);
        anchorHint.VerticalAlignment=VerticalAlignment.Center;
        anchorHint.Width=196;
        anchorHint.Height=20;
        band.Children.Add(anchorHint);
        return new Border{Child=band,Padding=new Thickness(1,2,0,5)};
    }
    void SyncAnchorHint()
    {
        string title="",hint="";
        bool warn=false;
        if(session.EnteringPoint){
            title=locationIO.Reading?"正在读取剪贴板":locationIO.NeedsInput?"请重新粘贴或输入":BlankCommand?"请输入 tick 或 tick@轨道":"待定位 · 请按回车";
            hint=EntryHelp;warn=true;
        }else if(session.Viewing!=null){
            title=$"历史 · {session.NavigationTick}";
            hint="选同拍、细看和相对定位以当前历史位置为准。Esc 返回。";
        }else if(session.Pin is {} pin){
            bool exact=session.TypedPaste!=null;
            warn=pin.Tick<session.Origin||pin.Tick>session.Origin+session.Range;
            title=(exact?"精确":"锚点")+$" · {pin.Tick}  X{pin.Lane:D2}"+(warn?" · 屏外":"");
            hint=exact?"精确粘贴与移动对齐最早时刻和最左轨，换分度不改变坐标。":
                "Alt + 右键锚点跟随网格。粘贴对齐首选键，移动对齐最早时刻和最左轨。";
        }else if(session.Location is long t&&session.HasLanding){
            title=$"定位 · {t}";
            hint="已定位时间。若要锁定移动或粘贴目标，请输入 tick@轨道 或用 Alt + 右键。";
        }else if(!string.IsNullOrWhiteSpace(locationText.Text)){
            title="上次输入 · 未锁定";
            hint="当前没有锁定坐标，按回车重新定位。";
        }
        anchorHint.Text=title;
        anchorHint.Opacity=title.Length==0?0:1;
        anchorHint.IsHitTestVisible=title.Length!=0;
        anchorHint.Foreground=warn?Amber:Mint;
        ToolTip.SetTip(anchorHint,hint);
        Avalonia.Automation.AutomationProperties.SetName(anchorHint,title+" "+hint);
    }
}
