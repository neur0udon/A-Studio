using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
namespace AStudio;

internal sealed partial class DesktopWindow : Window
{
    static IBrush Brush(string hex)=>new SolidColorBrush(Color.Parse(hex));
    static readonly IBrush Mint=Brush("#6EF0D6"),Ink=Brush("#0B141D"),Text=Brush("#E0EBF6"),
        Soft=Brush("#A6B9CA"),PanelBlue=Brush("#152231"),ButtonBlue=Brush("#203344"),Amber=Brush("#FFC67A");
    readonly DeskStore store;
    readonly DeskPrefs prefs;
    readonly DeskSession session;
    readonly DeskCheckpoint checkpoint;
    readonly DeskKeys keys;
    readonly DeskCanvas canvas;
    readonly DeskInspector inspector;
    readonly DeskOverview overview;
    readonly ShortcutTips shortcuts=new();
    readonly Dictionary<string,Button> buttons=[];
    bool showTools;
    readonly TextBlock status=Label("",13),count=Label("",13);
    readonly string exports;
    readonly string titlePrefix;
    readonly Dictionary<string,Variant> brushes=new(){
        ["tap"]=Variant.Tap,["air"]=Variant.AirUC,["ex"]=Variant.ExUp,["fl"]=Variant.FlickAuto,["dm"]=Variant.Damage
    };
    bool modal,closed;
    RevisionKey displayed;
    string? lastPath;
    static TextBlock Label(string text,double size,IBrush? color=null)=>new(){
        Text=text,FontSize=size,Foreground=color??Text,VerticalAlignment=VerticalAlignment.Center,
        TextTrimming=TextTrimming.CharacterEllipsis
    };
    static StackPanel Row(int gap=5)=>new(){Orientation=Orientation.Horizontal,Spacing=gap,VerticalAlignment=VerticalAlignment.Center};
    static Border Band(Control child,int x=12,int y=7)=>new(){
        Child=child,Background=PanelBlue,Padding=new Thickness(x,y),BorderBrush=Brush("#304459"),BorderThickness=new Thickness(0,0,0,1)
    };
    static Control Rule()=>new Border{Width=1,Height=19,Background=Brush("#415565"),Margin=new Thickness(3,0)};
    Button Make(string id,string title,string hint){
        var button=new Button{Content=title,FontSize=13,Height=30,MinHeight=26,Background=ButtonBlue,
            Foreground=Text,BorderThickness=new Thickness(0),Padding=new Thickness(10,2),
            VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center,
            CornerRadius=new CornerRadius(5)};
        buttons.Add(id,button);
        button.Click+=(_,_)=>{
            InvokeAction(id);
            // Keep Tab access. Only reclaim focus left on the command itself,
            // never a dialog or a field opened by that command.
            if(!modal&&!closed&&button.IsKeyboardFocusWithin)FocusEditor();
        };
        shortcuts.Register(button,id,hint);return button;
    }
    internal DesktopWindow(){
        EditorFonts.Install();
        Background=Ink;Foreground=Text;FontFamily=EditorFonts.Family;
        MinWidth=900;MinHeight=565;Width=1120;Height=740;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var draft=DeskDraft.Read();
        if(draft!=null)
            throw new InvalidDataException("此稿来自旧版工作台，请使用原版本打开。原稿已保留。");
        titlePrefix=DeskIdentity.Name;
        exports=DeskProgram.Child(DeskProgram.Data,"exports");
        store=new(DeskProgram.Child(DeskProgram.Data,"store")){BinaryOnly=true};
        try{
            prefs=new(DeskProgram.Child(DeskProgram.Data,"prefs"));
            session=StartCleanSession();
            try{RestoreBrush81(prefs.LoadCurvesR7());}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException){
                curveNoticeR7="缓动偏好不可用，本次使用 S。";
            }
            displayed=session.Doc.View.Key;
            patternRevision=displayed;
            checkpoint=new(store,Report){AfterMinute932=AutoFile932};
            try{checkpoint.SetAutoSave813(prefs.LoadAutoSave813());}
            catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException){
                curveNoticeR7=(curveNoticeR7??"")+"自动保存偏好读取失败，本次已开启。";
            }
            canvas=new(session,()=>{
                if(patternBar?.IsVisible!=true)return false;
                ClosePattern();return true;
            });keys=new(session,InvokeAction);keys.Accepted+=CommandAccepted;
            inspector=new(session,InvokeAction);
            overview=new(session,StartTimeline,PaintTimeline,(seek,start)=>SeekRoad(seek??start));
            canvas.SwitchTool=InvokeAction;
            canvas.PrepareWheel=()=>{
                if(modal||closed||ViewingRoad||overview.Dragging||session.Router.Captured)return false;
                if(session.Router.Control.Pattern!=null||patternBar?.IsVisible==true||session.Viewing!=null){
                    Update("请先完成或取消当前预览，再打开工具轮盘。",true);return false;
                }
                if(displayed!=session.Doc.View.Key)return false;
                CloseQuick();keys.Cancel();return true;
            };
            Content=WithPreview(Layout());
            canvas.GestureChanged+=SaveButtons;
            session.Pinned+=RepositionClip;
            session.Signal+=Update;
            keys.Attach(this);
            coordCard110.GotFocus+=(_,e)=>cardKeyboardNavigation=e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
            coordCard110.AddHandler(PointerPressedEvent,(_,_)=>cardKeyboardNavigation=false,RoutingStrategies.Tunnel,true);
            AddHandler(KeyDownEvent,OnDown,RoutingStrategies.Tunnel);
            AddHandler(KeyUpEvent,OnUp,RoutingStrategies.Tunnel);
            Opened+=(_,_)=>{DeskProgram.Progress("opened");road.Focus();if(!string.IsNullOrWhiteSpace(prefs.Notice))RoadReport(prefs.Notice,true);else if(curveNoticeR7!=null)RoadReport(curveNoticeR7,true);};
            Deactivated+=(_,_)=>{
                road.AirWindowFocus(false);
                if(closed||modal)return;
                FinishCoordSave110();
                ClearFill108();
                heldTransport.Clear();heldRoadCommands.Clear();
                if(!ViewingRoad&&Rolling)PauseRoad();
                if(ViewingRoad){overview.CancelDrag();DropRoadGrab();PauseRoad();keys.Cancel();session.Router.Context(EditMode.Unfocused);return;}
                bool pending=session.Router.Control.Pattern!=null;
                StopInput();session.Router.Context(EditMode.Unfocused);
                if(pending)Update("窗口失去焦点，预览已取消，未应用到谱面。",true);
                else Redraw();
            };
            Activated+=(_,_)=>{road.AirWindowFocus(true);if(!closed&&!modal){
                if(ViewingRoad){RefreshRoadContext(true);road.Focus();RefreshRoad();}
                else{session.Router.Context(EditMode.Canvas);Redraw();}
            }};
            Closing+=(_,e)=>{
                FinishCoordSave110();
                DropRoadGrab();StopClock();canvas.CancelWheel();
                overview.CancelDrag();
                if(closed)return;
                if(modal){e.Cancel=true;return;}
                if(session.Router.Control.Pattern!=null){
                    e.Cancel=true;
                    if(IsActive)canvas.Focus();
                    Update(DeskCommands.ResolvePattern,true);
                    return;
                }
                if(packing813){e.Cancel=true;Report("工程打包中，完成后即可关闭。");return;}
                try{ApplyDelay();StoreSound813(true);checkpoint.Flush();FlushFile932();RememberView(CaptureView(),true);StopInput();}
                catch(Exception ex){e.Cancel=true;Update("未保存成功，窗口已保留。"+ex.Message,true);}
            };
            Closed+=(_,_)=>{closed=true;checkpoint.Dispose();store.Dispose();};
            Redraw();EnterRoad();RestoreSound813();
        }catch{checkpoint?.Dispose();store.Dispose();throw;}
    }
    string Notice(string normal)=>string.IsNullOrEmpty(prefs.Notice)?normal:prefs.Notice;
    Control Layout(){
        var page=new Grid{Background=Ink,RowDefinitions=new RowDefinitions("Auto,Auto,Auto,*,Auto")};
        void Add(Control c,int r){Grid.SetRow(c,r);page.Children.Add(c);}
        var left=Row(6);
        left.Children.Add(new TextBlock{Text="A  STUDIO",FontSize=16,FontWeight=FontWeight.Bold,
            Foreground=Mint,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(1,0,12,0)});
        var right=Row();
        right.Children.Add(Make("updates","检查更新","手动检查本地或共享目录，也可选择纯净 ZIP"));
        right.Children.Add(Make("keys","键位","调整播放和编辑快捷键"));
        right.Children.Add(Make("save","保存","Ctrl+S · 保存工作台和历史"));
        var localOnly=Make("keep-local","仅留本机","停止写回冲突的文件，进度保存在本机。可按 F8 另存。");
        localOnly.IsVisible=false;right.Children.Add(localOnly);
        right.Children.Add(Make("auto-save",AutoSaveCaption813,"每满现实时间 1 分钟保存已更改的工作稿。关闭后仍可手动保存，切稿、关窗和关联编辑也会存档。"));
        right.Children.Add(Make("exchange","互通","检查谱面并导出 Margrete MGXC，或生成和安装 2.50 自制曲包。"));
        right.Children.Add(Make("export","导出","F8 或 Ctrl+Shift+S · 导出 .astudio 工程，含谱面、线稿、Offset 和已关联的音乐。交给 Margrete 请用「互通」。"));
        var top=new DockPanel();
        DockPanel.SetDock(right,Dock.Right);top.Children.Add(right);top.Children.Add(left);
        var project=Band(top,10,4);
        var tools=Row(4);
        foreach(var (id,name,tip) in new (string,string,string)[]{
            ("select","选择","点选音符，拖中间移动，拖边缘改宽，拖空白框选。Ctrl + 右键查看参数。Shift 追加，Ctrl 扣除。按住右键滑动或按中键呼出轮盘"),("place","放置","在未占用的轨道放置，支持同拍多押"),
            ("box","框选","拖出框选范围，Shift 追加，Ctrl 只扣除框内的选择"),("width","改宽","拖动物件改变宽度"),
            ("erase","擦除","点击擦除可写物件")})tools.Children.Add(Make(id,name,tip));
        tools.Children.Add(Rule());
        tools.Children.Add(Make("tap","TAP","在地面放置 TAP。"));
        tools.Children.Add(Make("ex","ExTAP","放置 ExTAP，初始属性 U，改向需单独操作"));
        tools.Children.Add(Make("fl","FLICK","只直接放置 A，L/R 需选中 A 再改向"));
        tools.Children.Add(Make("air","AIR","在空中层放置 AIR UC。同一时刻可与可编辑地面键叠放。"));
        tools.Children.Add(Make("dm","DMG","特殊键 · DAMAGE"));
        tools.Children.Add(Rule());

        foreach(var tool in tools.Children.OfType<Button>()){
            tool.Padding=new Thickness(7,2);
            ToolTip.SetPlacement(tool,Avalonia.Controls.PlacementMode.Top);
        }
        var toolbar=new DockPanel();
        var perspective=Make("perspective","透视预览","在空白处或音符上右拖选笔刷，右键单击音符打开左上属性。拖动已有音符可移动或改宽。");
        perspective.Padding=new Thickness(9,2);
        DockPanel.SetDock(perspective,Dock.Right);
        toolbar.Children.Add(perspective);toolbar.Children.Add(tools);Add(Band(toolbar),1);
        Add(CreatePatternBar(),2);
        var body=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto")};
        inspector.Width=234;
        var area=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,*,Auto"),Margin=new Thickness(10,8,8,8)};
        area.Children.Add(LocationBar());

        Grid.SetRow(canvas,2);area.Children.Add(canvas);AttachQuick(area);
        var foot=Row();
        foot.Children.Add(Make("undo","撤销","撤销一组命令"));
        foot.Children.Add(Make("redo","重做","重做一组命令"));
        foot.Children.Add(Rule());
        foot.Children.Add(Make("home","起点","跳转至 tick 0"));
        foot.Children.Add(Rule());
        foot.Children.Add(Make("copy","复制","复制选中的短键"));
        foot.Children.Add(Make("paste","粘贴","右键空白处或 Alt + 右键设锚点，对齐首选键。输入 tick@轨 后精确对齐最早时刻和最左轨。"));
        var move=Make("pattern-move","移到锚点","选择已有短键，输入 tick@轨道 后回车或在画布按 Alt + 右键。最早时刻、最左轨同时对齐，整组预览后移动。");
        move.Padding=new Thickness(8,2);
        foot.Children.Add(move);foot.Children.Add(Rule());
        var footer=new Grid{ColumnDefinitions=new ColumnDefinitions("Auto,*")};
        footer.Children.Add(foot);
        Grid.SetColumn(count,1);count.Margin=new Thickness(5,0,0,0);footer.Children.Add(count);
        Grid.SetRow(footer,3);area.Children.Add(footer);
        body.Children.Add(area);
        Grid.SetColumn(inspector,1);body.Children.Add(inspector);Add(body,3);
        reviewPanel=ReviewPanel();reviewPanel.Width=234;
        Grid.SetColumn(reviewPanel,1);body.Children.Add(reviewPanel);
        var bar=new DockPanel();
        var review=Make("inspect","谱面校对","浏览当前谱面的物件、时间事件和原始位置。再次点击收起。");
        review.Margin=new Thickness(10,0,0,0);
        DockPanel.SetDock(review,Dock.Right);
        bar.Children.Add(review);
        var more=Make("more-tools","工具与历史","显示或收起选区批量操作、片段、历史和还原功能");
        more.Margin=new Thickness(8,0,0,0);
        DockPanel.SetDock(more,Dock.Right);bar.Children.Add(more);
        var rescue=Make("rescue","救援副本","将本窗口已打开的谱面、历史和可恢复的线稿另存到 data/exports。尚未应用的预览不写入，原存档保持不变。");
        rescue.IsVisible=false;
        rescue.Margin=new Thickness(12,0,0,0);
        DockPanel.SetDock(rescue,Dock.Right);

        var current=Make("save-current","仅存当前稿","只尝试保存当前稿的谱面及历史。不会清除其他稿件的存档异常。");
        current.IsVisible=false;
        current.Margin=new Thickness(10,0,0,0);
        DockPanel.SetDock(current,Dock.Right);
        dragMessage.IsVisible=false;
        var messages=new Grid();
        messages.Children.Add(status);messages.Children.Add(dragMessage);
bar.Children.Add(messages);
        Add(Band(bar,12,4),4);return project;
    }
    void Safe(Action action){
        try{action();}catch(Exception e){Update(e.Message,true);}
    }
    void Report(string text){
        bool failed=text.Contains("失败",StringComparison.Ordinal);
        if(!failed&&session.Router.Control.Pattern!=null)text+="（仅已提交内容，预览未应用）";
        Update(text,failed);
    }
    void Update(string message,bool error){
        if(closed)return;
        if(error){StopClock();overview.CancelDrag();canvas.CancelWheel();}
        if(error&&ViewingRoad)DropRoadGrab();
        if(!string.IsNullOrWhiteSpace(message)){
            string full=message;
            if(error&&checkpoint.StorageFault){
                var issue=store.ReviewSave(session.Track,session.Doc);
                if(message.StartsWith("当前稿保存失败",StringComparison.Ordinal)){
                    message=$"当前稿保存失败 {session.Track}  ·  请保留窗口，或点「救援副本」";
                }else if(message.StartsWith("当前稿已保存",StringComparison.Ordinal)){
                    message+=$"  ·  仍待复核 {issue.Failed}  ·  修复后按 Ctrl+S";
                }else if(checkpoint.LastSaveError is {Length:>0} last&&message.Contains(last,StringComparison.Ordinal)){
                    string issueType=checkpoint.SharedFile?"文件被占用":"全量保存失败";
                    string next=issue.Current?"可尝试仅存当前稿":"处理后按 Ctrl+S 复核";
                    message=$"{issueType} {issue.Failed}  ·  {next}";
                }
                full=(message==full?"":message+"\n")+issue.Detail+"\n"+full;
            }
            status.Text=message;status.Foreground=error?Amber:Soft;
            ToolTip.SetTip(status,full+(lastPath!=null?"\n上次导出  "+lastPath:""));
        }
        Redraw();
        if(!string.IsNullOrWhiteSpace(message)){
            RoadReport(message,error);
        }
    }
    void Redraw(){
        var frame=session.Doc.View;
        if(displayed!=frame.Key){
            if(displayed.Document==frame.Key.Document)checkpoint.Changed();
            displayed=frame.Key;
        }
        if(road.Data is {} old&&old.Frame.Key.Document!=frame.Key.Document){
            FinishRoadEdit();road.Data=null;heldRoadCommands.Clear();heldTransport.Clear();
            MountRoad();
        }
        string layout=session.Track;
        session.StorageFault=checkpoint.StorageFault;
        SaveButtons();
        bool changed=session.HasUnsaved||Pending932;
        RefreshTitle932();
        string sync=session.StorageFault?"存档异常":target932!=null?FileStatus932:session.HasUnsaved?"待保存":"已同步";
        count.Text=$"{frame.Items.Length} 个物件   ·   r{frame.Key.Revision}   ·   {sync}";
        if(frame.Ledger.NearLimit)count.Text+=$"  ·  历史 {100d*frame.Ledger.Receipt/LedgerSize.Limit:F1}%";
        count.Foreground=session.StorageFault||changed||frame.Ledger.NearLimit?Amber:Soft;
        bool exportable=frame.Ledger.CanExport(frame.Dirty);
        var details=$"当前导出日志 {frame.Ledger.ExportBytes(frame.Dirty):N0} 字节 / 64 MiB";
        if(session.StorageFault)details=store.ReviewSave(layout,session.Doc).Detail+"\n可单独保存当前稿，或用「救援副本」另存已打开的谱面和历史。排除故障后按 Ctrl+S 复核全部。\n"+details;
        bool stopped=(frame.UndoCount>0&&!frame.Ledger.CanWalk(frame,true))||
                     (frame.RedoCount>0&&!frame.Ledger.CanWalk(frame,false));
        if(!exportable||stopped)count.Text+="  ·  容量不足";
        ToolTip.SetTip(count,details+(!exportable?"\n旧日志超限。请保存工作台，从副本恢复较早版本。":
            stopped?"\n部分历史操作空间不足。请保存并导出副本。":
            frame.Ledger.NearLimit?"\n接近单份历史容量限制，请及时保存并导出副本。":""));
        SyncNumbers();
        string tool=session.Router.Tool.ToString().ToLowerInvariant();
        foreach(var (id,b) in buttons){
            bool selected=id==layout||id==tool||id=="auto-save"&&checkpoint.AutoSave813||brushes.TryGetValue(id,out var kind)&&kind==session.Kind;
            b.Background=selected?Mint:id=="perspective"?Brush("#324C68"):id is "rescue" or "save-current"?Brush("#814824"):id=="export"?Brush("#28576A"):ButtonBlue;
            b.Foreground=selected?Ink:Text;
        }
        buttons["tap"].IsEnabled=buttons["air"].IsEnabled=frame.NativeLayers;
        buttons["place"].IsEnabled=!session.BrushUnavailable;
        buttons["paste"].Content=session.TypedPaste!=null?"精确粘贴":"粘贴";
        shortcuts.Update(session.Router);
        session.RefreshDetail();
        var detail=buttons["locate-detail"];
        detail.Content=session.InDetail?"还原":"细看";
        if(session.InDetail){detail.Background=Mint;detail.Foreground=Ink;}
        CheckQuick();SyncPattern();if(patternBar?.IsVisible==true)session.EndViewing(false);SyncAnchorHint();inspector.RefreshState();RefreshReview();canvas.InvalidateVisual();overview.InvalidateVisual();if(ViewingRoad)RefreshRoad();else RefreshFlat();
    }
    readonly TextBlock dragMessage=Label("",13,Mint);
    void PaintTimeline(){
        road.ScrubTick=overview.Dragging?overview.VisualOrigin:null;
        if(closed||road.Data is not {} data)return;
        if(overview.Dragging){
            UpdateDisplay(data,overview.VisualOrigin);
            RoadReport(overview.DragHint);
            road.InvalidateVisual();
        }else RefreshRoad();
    }
    void StopInput(){
        overview.CancelDrag();
        CloseQuick();
        session.EndViewing(false);
        ClosePattern();
        canvas.ResetGesture();keys.Cancel();session.Router.Cancel();session.Cursor=null;session.ReleaseAnchor();
    }
    void CommandAccepted(string id){
        ClosePattern();
        if(id.StartsWith("filter:",StringComparison.Ordinal)){
            string label=id switch{"filter:tap"=>"TAP","filter:air"=>"AIR UC","filter:ex"=>"ExTAP","filter:flick"=>"FLICK",_=>"DAMAGE"};
            session.Notify($"已筛选 · 选区仅保留 {session.Router.Control.Selection.Length} 枚 {label} · 谱面未变");
            return;
        }
        session.Notify(DeskCommands.ButtonId(id)=="selection.paste"&&session.Router.LastPaste is {} pasted?
            pasted:DeskCommands.Feedback(id)??"操作完成。");
    }
    void OnDown(object? sender,KeyEventArgs e){
        if(modal||closed||e.Handled||!IsActive||keys.Composing)return;
        if(dividerPicker.IsDropDownOpen||bendPicker110 is {IsDropDownOpen:true}||
           directionPickerR7 is {IsDropDownOpen:true}||e.Source is ComboBox{IsDropDownOpen:true})return;
        if(VolumeEditing81)return;
        if(TimingEditing81&&(timingPanel81.IsKeyboardFocusWithin||e.Key==Key.Escape)){
            if(e.Key==Key.Escape){CloseTiming81();e.Handled=true;}
            return;
        }
        if(coords110!=null&&coordCard110.IsKeyboardFocusWithin){
            if(e.Source is ComboBox&&e.Key is Key.Enter or Key.F4)return;
            if(e.Source is Button&&e.Key==Key.Enter)return;
            if(cardKeyboardNavigation&&e.Source is Button or ComboBox&&e.Key==Key.Space)return;
            if(e.Key==Key.S&&e.KeyModifiers==KeyModifiers.Control){
                Safe(()=>{SaveStage();Report(SavedText());});e.Handled=true;return;
            }
            // Text fields retain their own text undo. A checkbox or a closed
            // easing list still lets the user undo the last chart operation.
            if(e.Source is not TextBox&&coords110.Input==null&&DeskKeys.TryChord(e,out var chord)&&
               HistoryAction110(chord) is {} history){
                e.Handled=true;
                if(heldRoadCommands.Add(e.Key)){CloseCoord110(true);RoadCommand(history);}
                return;
            }
            if(PlaybackKey(e,true)){e.Handled=true;return;}
            if(e.Key==Key.Escape){CloseCoord110(true);e.Handled=true;}
            else if(e.Key==Key.Enter&&e.Source is not Button){UpdateCoord110(true);e.Handled=true;}
            return;
        }
        if(RoadCaptured&&(!ChoosingWheel||e.Key==Key.Escape)){
            if(e.Key==Key.Escape){DropRoadGrab();RefreshRoadTools();}
            else if(NoteDragR2&&!keys.Filtered(e))PlaybackKey(e);
            e.Handled=true;return;
        }
        if(canvas.WheelEngaged){
            if(e.Key==Key.Escape)canvas.CancelWheel();
            e.Handled=true;return;
        }
        if(overview.Dragging){
            if(e.Key==Key.Escape)overview.CancelDrag();
            e.Handled=true;return;
        }
        if(keys.Filtered(e))return;
        if(heldRoadCommands.Contains(e.Key)||PlaybackKey(e)){e.Handled=true;return;}
        if(ViewingRoad){RoadKey(e);return;}
        if(Rolling&&e.Key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)){
            if(e.Key!=Key.Escape&&!DeskKeys.IsHost(e)&&
               (!DeskKeys.TryChord(e,out var input)||!session.Router.Keys.Values.Contains(input)))return;
            PauseRoad();
            if(e.Key==Key.Escape){e.Handled=true;return;}
        }
        Safe(()=>{
            if(e.Key==Key.Escape){
                if(quickTarget!=null){CloseQuick();canvas.Focus();e.Handled=true;return;}
                if(!keys.CanCancel(e))return;
                if(session.EndViewing(true)){
                    e.Handled=true;session.Notify("已返回查看历史前的视野，谱面未变。");return;
                }
                StopInput();
                session.Notify("已取消手势");e.Handled=true;return;
            }
            if(keys.Down(e)){CloseQuick();e.Handled=true;Redraw();}
        });
    }
    void OnUp(object? sender,KeyEventArgs e){
        if(!modal&&!closed&&e.Key is Key.LeftShift or Key.RightShift&&!e.KeyModifiers.HasFlag(KeyModifiers.Shift)){
            if(roadGrab?.Tool=="fill108")DropRoadGrab();
            if(fillStart108!=null)ClearFill108();
        }
        if(heldTransport.Remove(e.Key)||heldRoadCommands.Remove(e.Key)){e.Handled=true;return;}
        if(!modal&&!closed&&!ViewingRoad&&!e.Handled)Safe(()=>{if(keys.Up(e)){e.Handled=true;Redraw();}});
    }
    void Configure(int width,int grid,Variant kind){
        if(width!=session.Width||grid!=session.Divisions||kind!=session.Kind)
        {
            var next=session.ProjectPin(grid);
            prefs.Save(session.Router,width,grid,kind);
            if(next is {} point)session.SetGridPin(point);
        }
    }
    async void Bindings(){
        try{
            heldTransport.Clear();heldRoadCommands.Clear();
            if(Rolling)PauseRoad();
            modal=true;
            if(ViewingRoad){DropRoadGrab();keys.Cancel();}else StopInput();
            session.Router.Context(EditMode.Binding);
            var dialog=new DeskBindingWindow(prefs,session.Router);
            await dialog.ShowDialog(this);
            Report(dialog.Applied?dialog.ResultText:"已返回画布");
        }catch(Exception e){session.Error(e);}
        finally{
            modal=false;
            if(!closed){
                if(ViewingRoad)RefreshRoadContext();
                else session.Router.Context(EditMode.Canvas);
                FocusEditor();Redraw();
            }
        }
    }
    bool CanSaveCurrent()=>!closed&&!modal&&checkpoint.StorageFault&&!session.Router.Captured&&
        session.Viewing==null&&session.Router.Control.Pattern==null&&session.Router.Control.Preview.IsEmpty&&
        displayed==session.Doc.View.Key&&store.ReviewSave(session.Track,session.Doc).Current;
    void SaveButtons(){
        if(closed)return;
        var frame=session.Doc.View;
        buttons["export"].IsEnabled=!packing813&&frame.Ledger.CanExport(frame.Dirty);
        buttons["keep-local"].IsVisible=failure932!=null&&target932!=null&&write932==null;
        bool fault=checkpoint.StorageFault;
        buttons["rescue"].IsVisible=fault;
        buttons["rescue"].IsEnabled=fault&&!session.Router.Captured;
        var current=buttons["save-current"];
        current.IsVisible=fault;
        current.IsEnabled=CanSaveCurrent();
        if(!fault)return;
        var issue=store.ReviewSave(session.Track,session.Doc);
        string why=current.IsEnabled?"仅提交当前稿与历史，其他稿件保持原状。":
            !issue.Current?"当前稿没有待保存修订。":"请先完成拖动、预览或历史查看。";
        ToolTip.SetTip(current,why+"\n"+issue.Detail+"\n排除故障后按 Ctrl+S 全量复核。");
    }
    void SaveOne(){
        if(!CanSaveCurrent())return;
        string id=session.Track;
        try{
            checkpoint.SaveCurrent(store,id,session.Doc,displayed);
            FocusEditor();
            Update($"当前稿已保存 {id} · r{session.Doc.View.Key.Revision}",true);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException){
            Update($"当前稿保存失败 {id}。请保留窗口，可点「救援副本」。"+e.Message,true);
        }
    }
    void RescueOpened(){
        if(!checkpoint.StorageFault||session.Router.Captured)return;
        try{
            var batch=store.Rescue(exports,book);
            lastPath=batch.Directory;
            string summary=batch.Incomplete.Length!=0?
                $"线稿未能全部救出，请保留原工作台（{string.Join("、",batch.Incomplete)}） · 已存 {batch.Count} 份谱面和历史":
                $"已救援 {batch.Count} 份谱面及历史 · 含 {batch.Layers} 份线稿 · 原存档未变";
            Update($"{summary} · data/exports/{Path.GetFileName(lastPath)}",true);
        }catch(Exception ex){
            Update("救援失败  ·  存档异常仍待处理，请保留窗口。"+ex.Message,true);
        }
    }
    string AutoSaveCaption813=>checkpoint.AutoSave813?"自动保存 开":"自动保存 关";
    void ToggleAutoSave813(){
        bool enabled=!checkpoint.AutoSave813;
        checkpoint.SetAutoSave813(enabled);
        var button=buttons["auto-save"];
        button.Content=AutoSaveCaption813;
        button.Background=enabled?Mint:ButtonBlue;
        button.Foreground=enabled?Ink:Text;
        try{prefs.SaveAutoSave813(enabled);}
        catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException){
            Update($"本次已{(enabled?"开启":"关闭")}自动保存，下次启动设置未能写入。"+e.Message,false);
        }
        FocusEditor();
    }
    void InvokeAction(string id){
        if(RoadCaptured&&!ChoosingWheel)return;
        if(ChoosingWheel&&id is ("keys" or "updates" or "new-copy" or "my-sheets" or "export" or "exchange" or "rescue"))
            DropRoadGrab();
        if(overview.Dragging||canvas.WheelEngaged){Redraw();return;}
        CloseQuick();
        if(modal||closed)return;
        Safe(()=>{
            if(id=="auto-save"){ToggleAutoSave813();return;}
            if(id=="keep-local"){KeepLocal932();return;}
            if(TransportAction(id))return;
            bool project=id is "keys" or "updates" or "new-copy" or "my-sheets" or "save" or "export" or "exchange" or "rescue" or "save-current";
            if(ViewingRoad&&!project){RoadAction(id);return;}
            if(id=="perspective"){FocusEditor();return;}
            if(Rolling)PauseRoad();
            if(project&&ViewingRoad)KeepPosition();
            if(id is "more-tools" or "inspect"&&session.Router.Captured)throw new InvalidOperationException("请先完成拖动，或按 Esc 取消。");
            if(id=="more-tools"){
                showTools=reviewPanel.IsVisible||!showTools;reviewPanel.IsVisible=false;
                canvas.Focus();Redraw();return;
            }
            if(id=="inspect"||id.StartsWith("inspect-",StringComparison.Ordinal)){ReviewAction(id);return;}
            if(session.Viewing!=null&&(id.StartsWith("pattern",StringComparison.Ordinal)||
               id is "editable" or "copy" or "paste"||id.Contains(':')))
                throw new ChartEditException("GUIDE","正在查看历史。请先按 Esc 返回，或点击画布退出查看。");
            if(id.StartsWith("pattern",StringComparison.Ordinal)){PatternAction(id);return;}
            if(id.StartsWith("locate-",StringComparison.Ordinal)){Locate(id);return;}
            if(id=="keys"){Bindings();return;}
            if(id=="updates"){ShowUpdates935();return;}
            if(id is "new-copy" or "my-sheets"){ApplyDelay();StoreSound813(true);}
            if(id is "new-copy" or "my-sheets"){ShowLibrary();return;}
            if(id is "view-undo" or "view-redo"){HistoryLocation(id=="view-undo");return;}
            if((id is "save" or "save-current" or "export" or "exchange")&&session.Router.Control.Pattern!=null){
                canvas.Focus();
                Update(DeskCommands.ResolvePattern,true);
                return;
            }
            if(session.Router.Captured)throw new InvalidOperationException("请先完成拖动，或按 Esc 取消。");
            if(id=="rescue"){RescueOpened();return;}
            if(id=="save-current"){SaveOne();return;}
            FocusEditor();
            if(id is not ("in" or "out" or "home" or "save" or "export" or "exchange")&&DeskCommands.ButtonId(id)==null&&!brushes.ContainsKey(id))ClosePattern();
            switch(id){
                case "save":SaveStage();session.Notify(SavedText());return;
                case "exchange":ShowMargreteR8();return;
                case "export":ExportProject813();return;
                case "home": canvas.Jump(0);return;
            }
            if(brushes.TryGetValue(id,out var brush)){
                if(!session.Doc.View.NativeLayers&&brush is Variant.Tap or Variant.AirUC)throw LaneClaims.LayerDenied();
                Configure(session.Width,session.Divisions,brush);id="place";
            }
            if(id=="paste"){
                if(session.Cursor is not {} target)throw new ChartEditException("ANCHOR","请先在谱面按 Alt + 右键定位粘贴锚点。");
                session.Router.Anchor(target);
            }
            if(!DeskCommands.Execute(session.Router,session.Doc,displayed,id))throw new InvalidOperationException("未知操作");
            CommandAccepted(id);
        });
    }
}
