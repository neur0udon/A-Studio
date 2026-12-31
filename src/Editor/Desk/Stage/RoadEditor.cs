using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
namespace AStudio;

internal sealed partial class DesktopWindow
{
    // No creation is the default. Picking a brush enables placement. The flat
    // canvas stays disabled and no command may outlive its physical revision.
    bool roadEditing;
    string roadTool="select";
    int roadWidth;
    bool crushPlane109;
    bool PlanePen109(string pen)=>pen=="line"||pen=="crush"&&(crushPlane109||sliceEdit?.Shape.Pen=="crush");
    static readonly string[] fullWheel=["grid","ex-toggle","sky","slide","hold","tap","select","fl"];
    internal static string StageId(int slot)=>fullWheel[slot];
    static readonly string[] shortWheel=fullWheel;
    static readonly string[] skyBrushes=["air","line","airhold","action","crush","down"];
    int skySlot=-1;
    bool exEnabled;
    static readonly IBrush ExOn=Brush("#FFCC64");
    const string BrushExTip="切换随后绘制的 Tap、Hold 和 Slide 起点的 EX。";
    const string SelectedExTip="只切换当前音符的 EX。取消选择后恢复画笔设置。";
    // The wheel edits the placement preset. Only the toolbar temporarily
    // targets the same single note as the inspector. Never borrow the last
    // key highlighted by continuous painting as an implicit edit target.
    readonly record struct ExTarget(InkPath? Path,int Row,bool On){
        internal bool Writable=>Path==null||!Path.Nodes[0].Guide&&!Path.SharedHead813;
    }
    ExTarget? SelectedEx(){
        if(!roadEditing||!ViewingRoad||closed||road.Data is not {} data||book.Error!=null||
           roadTool!="select"&&!InspectingR5||trail!=null||sliceTick!=null||coords110?.Input!=null||
           road.MarkedAction!=null||road.ActionsR7.Count!=0||road.RangeTickR7!=null||
           road.Parts.Count>1||data.Frame.Key!=session.Doc.View.Key)return null;
        var rows=StageRouter.Control.Selection;
        if(road.Marked.Count==1&&rows.IsEmpty&&
           book.FindPath(road.Marked.First()) is {Pen:"hold" or "slide" or "tap"} path)
            return new(path,-1,path.Ex);
        if(road.Marked.Count==0&&rows is [var index]&&data.Frame is {WorkingCopy:true,NativeLayers:true} frame&&
           (uint)index<frame.Items.Length&&frame.Items[index].Reference?.Short is {Type:1 or 2} tap)
            return new(null,index,tap.Type==2);
        return null;
    }
    void SyncToolbarEx(){
        if(closed||!roadEditing||!buttons.TryGetValue("pen-ex-toggle",out var button))return;
        var target=SelectedEx();
        bool on=target?.On??exEnabled;
        button.Background=on?ExOn:ButtonBlue;
        button.Foreground=on?Ink:Text;
        button.IsEnabled=target==null||!Rolling&&target.Value.Writable;
        var tip=target==null?BrushExTip:target.Value.Writable?SelectedExTip:"此线段没有独立起点，不能设置 EX。";
        if(!Equals(ToolTip.GetTip(button),tip))ToolTip.SetTip(button,tip);
        Avalonia.Automation.AutomationProperties.SetName(button,target==null?
            (on?"画笔 EX 开":"画笔 EX 关"):(on?"当前音符 EX 开":"当前音符 EX 关"));
    }
    void ToggleToolbarEx(){
        if(SelectedEx() is not {} target){ChangeRoadTool("ex-toggle");return;}
        if(!target.Writable||!CanEditRoad||writingCoord110)return;
        // Cycle, box-select and closing the card can leave a real selection
        // without controls. Bind it before using the inspector's single
        // transaction (including native SetEx row replacement and rollback).
        if(coords110==null){
            if(target.Path is {} path)OpenSegment110(path,Math.Max(0,road.PartR5(path)),0);
            else OpenNativeCoord110(target.Row,road.Data!.VisibleNodeR6(target.Row),0);
        }
        FlushCoord110();
        if(invalidCoord110){RoadReport("请先检查当前音符的参数。",true);return;}
        if(coords110 is not {} live||!CoordLive110(live)||live.Path?.Id!=target.Path?.Id||
           live.Row!=target.Row||InspectorEx110(live) is not bool state||inspectorEx is not {IsEnabled:true} box)return;
        box.IsChecked=!state;
    }
    static bool IsSky(string pen)=>pen is "air" or "down" or "line" or "crush" or "airhold" or "action";
    static bool IsPath(string pen)=>pen is "hold" or "slide" or "line" or "crush" or "airhold" or "action";
    bool StageBrush(string tool,out Variant kind){
        if(UsesArrow(tool)){kind=default;return false;}
        if(tool=="tap"&&exEnabled){kind=Variant.ExUp;return true;}
        return brushes.TryGetValue(tool,out kind);
    }
    string lastRoadBrush="tap";
    Border roadTools=null!;
    StackPanel roadButtons=null!;

    sealed record RoadGrab(IPointer Pointer,MouseButton Button,ulong Stamp,RevisionKey Key,
        SightPlane Plane,Point Start,Point Hub,double Radius,bool Native,string Tool,RoadHit? Hit,double Scaling);
    RoadGrab? roadGrab;
    bool roadWheelPending,scrolledRightR5;
    int roadSlot=-1;
    bool RoadCaptured=>roadGrab!=null;
    bool DraggingBox=>roadGrab is {Button:MouseButton.Left,Tool:"box"};
    bool ChoosingWheel=>roadGrab is {Button:MouseButton.Right};
    bool RoadWheel=>roadGrab is {Button:MouseButton.Right or MouseButton.Middle}&&!roadWheelPending;
    string? RoadSlotId=>roadSlot<0||roadGrab==null?null:roadSlot switch{
        2=>skyBrushes[skySlot<0?lastSky81:skySlot],
        5 when detailSlot<0&&lastDamage81=>"dm",
        _=>fullWheel[roadSlot]
    };
    static readonly Pen RoadGood=new(Mint,1.65),RoadBad=new(Brush("#FF8276"),1.9);
    static readonly IBrush RoadZone=Brush("#3063F6D7");
    (long Tick,int X,int Width,Variant Kind,bool Valid)? roadGhost;
    Point? roadBox;
    InputRouter StageRouter=>session.Router;
    private Control MakeRoadTools(){
        var tools=Row(3);
        void Tool(string id,string title,string tip,int width=0)=>tools.Children.Add(PlaybackButton("pen-"+id,title,tip,width));
        void HistoryIcon(string key,string title,string geometry){
            Tool(key,title,title,35);
            var b=buttons["pen-"+key];
            b.Content=new PathIcon{Width=20,Height=16,Data=Geometry.Parse(geometry)};
            Avalonia.Automation.AutomationProperties.SetName(b,title);
        }
        Tool("ex-toggle","EX",BrushExTip,42);
        HistoryIcon("undo","撤销","M 1,10 L 8,3 L 9.6,4.6 L 5.3,8.9 C 17,-0.8 26,4.3 24,17 L 21.5,17 C 23,7 17.3,2.8 6.2,10 L 12,10 L 12,12.3 L 1,12.3 Z");
        HistoryIcon("redo","重做","M 25,10 L 18,3 L 16.4,4.6 L 20.7,8.9 C 9,-0.8 0,4.3 2,17 L 4.5,17 C 3,7 8.7,2.8 19.8,10 L 14,10 L 14,12.3 L 25,12.3 Z");
        Tool("delete","删除","删除选中音符，可撤销。");
        Tool("cycle","叠键","轮换上次点选的重叠记录");
        roadButtons=tools;
        roadTools=Band(tools,10,3);roadTools.IsVisible=false;
        road.PointerGuides814=PaintPointerGuides814;
        road.Overlay=AirOverlay110;
        road.HoldGridState110=AirHoldGrid110;
        coordCard110.GotFocus+=(_,_)=>{if(coords110?.Path?.Pen=="airhold")road.InvalidateVisual();};
        coordCard110.AddHandler(TextBox.TextChangedEvent,(_,_)=>{
            if(coords110?.Path?.Pen=="airhold")road.InvalidateVisual();
        });
        wheelTimerR7.Tick+=StepWheelR7;
        road.AddHandler(PointerPressedEvent,RoadDown,RoutingStrategies.Tunnel);
        road.PointerMoved+=(_,e)=>{
            TrackClock813(e);
            if(!RoadCaptured&&e.KeyModifiers==KeyModifiers.None&&AirBarState110() is {} b&&
                BarArea110(road.Plane,b).Contains(e.GetPosition(road))){
                if(!b.Menu&&cachedBar110!=null)ClearBrushHover();
                return;
            }
            RoadMove(road,e);
            RememberBar110();
        };
        road.PointerExited+=(_,_)=>{HideClock813();ClearBrushHover();};
        road.PointerEntered+=(_,e)=>TrackClock813(e);
        road.PointerReleased+=RoadUp;
        road.PointerCaptureLost+=(_,e)=>{if(roadGrab?.Pointer==e.Pointer)DropRoadGrab();};
        road.LostFocus+=(_,_)=>DropRoadGrab();
        road.SizeChanged+=(_,_)=>DropRoadGrab();
        road.DetachedFromVisualTree+=(_,_)=>{HideClock813();DropRoadGrab();};
        return roadTools;
    }
    void BeginRoadSession(){
        DropRoadGrab();
        roadEditing=true;roadTools.IsVisible=true;
        road.Editing=true;road.Assist=false;
        roadWidth=session.Width;roadTool="select";OpenPaths();
        lastRoadBrush="tap";
        RefreshRoadContext();
    }
    void RefreshRoadContext(bool activating=false){
        if(!ViewingRoad)return;
        StageRouter.Context(!activating&&!IsActive?EditMode.Unfocused:Rolling&&!dragEventR2?EditMode.Playing:
            roadEditing?EditMode.Canvas:EditMode.Perspective);
    }
    int[] roadStack=[];
    bool BlockDeleteR7=>HiddenNoteR5||!road.Air&&road.Data is {} data&&
        StageRouter.Control.Selection.Any(i=>data.VisibleNodeR6(i).Elevated);
    void RefreshRoadTools(){
        if(road.Data is not {} data)return;
        var gridButton=buttons["stage-grid"];
        gridButton.Content=road.ShowLines?"网格 开":"网格 关";
        gridButton.Background=road.ShowLines?Mint:ButtonBlue;gridButton.Foreground=road.ShowLines?Ink:Text;
        if(!roadEditing)return;
        var exButton=buttons["pen-ex-toggle"];
        skyButton108.IsEnabled=!Rolling&&book.Error==null;
        road.PickingHeight=PlanePen109(roadTool)||sliceEdit!=null;
        SyncCardR5();
        SyncToolbarEx();
        road.HideSelection=Rolling;road.Assist=!Rolling&&roadTool!="select";
        if(!NoteDragR2&&sliceEdit==null&&roadTool!="down"&&!brushes.ContainsKey(roadTool)&&!IsPath(roadTool))ClearBrushHover(remember:true);
        var frame=data.Frame;
        var selected=StageRouter.Control.Selection;
        
        SyncWidth81();
        densityInput.IsEnabled=!Rolling;
        buttons["density-less"].IsEnabled=prefs.CurrentDensity!="1";
        buttons["pen-undo"].IsEnabled=book.CanUndo||PendingHead||sliceTick!=null;
        buttons["pen-redo"].IsEnabled=book.CanRedo&&sliceTick==null;
        buttons["pen-cycle"].IsEnabled=PileSize>1;
        buttons["pen-delete"].IsEnabled=(road.Marked.Count+road.ActionsR7.Count+selected.Length>0)&&
            selected.All(i=>frame.Items[i].Reference!=null);
        if(BlockDeleteR7||road.RangeTickR7!=null)buttons["pen-delete"].IsEnabled=false;
        if(Rolling||book.Error!=null){
            foreach(var button in roadButtons.Children)if(button!=exButton)button.IsEnabled=false;
        }
        if(checkpoint.StorageFault){
            stageReadout.Foreground=Amber;stageReadout.Text="存档异常 · 更改仍在内存中，可另存救援副本";return;
        }
        if(book.Error!=null){RoadReport(book.Error,true);return;}
        if(!Rolling&&fillStart108!=null&&!fillCover108.IsVisible){
            RoadReport("缓动填充 · 按住 Shift 选择第二颗音符");return;
        }
        if(!Rolling&&roadTool=="select"){
            if(batchArmed81 is {} armed){
                RoadReport($"{(armed.Copy?"复制":"剪切")} · 按住左键选起拍和预览 · 松开落下 · Esc 取消");return;
            }
            if(road.RangeTickR7 is long first){RoadReport($"起点 {first} t · Shift + 左击选择另一拍");return;}
            if(road.BatchR7&&JoinSelection81(out _,out _)){
                RoadReport($"左拖移动 · 合并 Slide · J 中继点 · Shift+J 控制点{MirrorHint813()}");return;
            }
            if(road.BatchR7){RoadReport($"已选 {BatchCountR7()} 项 · 左拖移动 · {PlayHint("selection.copy")} 复制 · Ctrl+X 剪切{MirrorHint813()} · {PlayHint("selection.delete")} 删除");return;}
            if(road.Parts.Count>1){RoadReport($"已选 {road.Parts.Count} 段 · 拖动平移 · Delete 删除");return;}
        }
        if(!Rolling&&roadTool=="action"){
            RoadReport(ActionOwnerR3() is {} parent?$"{PenName(parent.Pen)} · 添加 Action":SelectForActionR3);
            return;
        }
        if(!Rolling&&road.Air&&sliceEdit==null&&StagedAirR3(roadTool)){
            RoadReport(AirPromptR3());return;
        }
        if(!Rolling&&sliceTick is long when){
            RoadReport((inserting109?"插入节点":PenName(sliceEdit?.Shape.Pen??roadTool))+$" · {when} t · 选 X 和高度 Z");return;
        }
        if(!Rolling&&trail is {} line){
            RoadReport(line is {Pen:"slide",Nodes.Length:>=2}
                ? $"Slide · 已画 {line.Nodes.Length-1} 段 · 左键续写 · 右键或 Enter 收笔"
                : (line.Ex?"EX ":"")+PenName(line.Pen)+" · 选择尾点 · 右拖取消");
            return;
        }
        stageReadout.Text="";
    }
    void RoadReport(string message,bool blocked=false){
        if(checkpoint.StorageFault&&!blocked)return;
        stageReadout.Text=message;stageReadout.Foreground=blocked?Amber:Mint;
    }
    void DropRoadGrab(){
        batchDrag81=null;batchGhost81=null;
        ResetPointer110();
        cachedBar110=null;
        CloseArrowMenu();
        ClearBrushHover();
        fillAim108=null;
        pathGrip=null;ClearPathGhost();
        var held=roadGrab;roadGrab=null;
        widthOrigin81=null;freeDraw81=false;
        if(widthDraft81!=null){widthDraft81=null;SyncNumbers();}
        ResetWheelR7();
        detailSlot=skySlot=roadSlot=-1;roadWheelPending=scrolledRightR5=false;cancelTrailR5=null;cancelHotR5=false;roadBox=null;roadGhost=null;
        if(held is {} g&&g.Pointer.Captured==road)g.Pointer.Capture(null);
        ResizeCursor(false);
        if(held!=null&&!closed&&roadEditing&&ViewingRoad)RefreshRoadTools();
        road.InvalidateVisual();
    }
    void FinishRoadEdit(){
        HideClock813();
        batchArmed81=null;
        CloseCoord110();
        ClearFill108();
        DropRoadGrab();
        EndPath();road.ClearMarksR5();overview.Paths=[];
        ResetPile();roadEditing=false;roadTools.IsVisible=false;
        road.Editing=false;road.Assist=false;
    }
    void StagedSelection(int[] indices){
        CloseCoord110();
        CloseArrowMenu();
        var data=road.Data!;
        StageRouter.Control.SelectAt(data.Frame.Key,false,indices);
        road.ClearMarksR5();
        data.Selected.Clear();data.Selected.UnionWith(indices);
        RefreshRoadTools();road.InvalidateVisual();
    }
    void StageCommit(Request request,RevisionKey expected,PenNode? precise=null){
        if(!CanEditRoad||expected!=session.Doc.View.Key)throw new InvalidOperationException("画面已变更，请重新点选。");
        if(ProjectTapR8(request)){PlaceProjectTapR8(expected,request);return;}
        var control=StageRouter.Control;
        int index=request.Action==EditKind.SetEx?session.Doc.View.Items.Length-1:
            request.Action==EditKind.Add?session.Doc.View.Items.Length:
            control.Selection is [var sel]?sel:-1;
        if(book.Error!=null)throw new IOException(book.Error);
        var follow=request.Action is EditKind.Move or EditKind.Width?FollowShortR8(index,precise,request):null;
        if(book.Serial>0||precise!=null||follow!=null)book.RequireCurrent();
        // Keep a prepared attachment at most one revision ahead of disk.
        if((follow!=null||precise is {} target&&book.NeedsOffsetR6(index,target,out _))&&
           (session.HasUnsaved||checkpoint.StorageFault))checkpoint.Flush();
        ExecuteFollowR8(request,expected,index,follow);
        book.Native(session.Doc.LastEntryR6);
        road.ClearMarksR5();
        var frame=session.Doc.View;
        if((request.Action is EditKind.Add or EditKind.Move or EditKind.Width or EditKind.Turn or EditKind.SetEx)&&
           (uint)index<frame.Items.Length&&frame.Items[index].Reference!=null)
            control.SelectAt(frame.Key,false,index);
        ResetPile();flatData=null;ClearMark();
        try{
            var offset=precise is {} site&&book.NeedsOffsetR6(index,site,out var part)?part:null;
            if(offset!=null||follow?.Moved!=null){
                int before=book.Serial;
                try{SaveFollowR8(follow,offset,checkpoint.Flush);}
                catch{
                    // No verified packet means no part of this edit may be
                    // autosaved. Otherwise keep *both* halves for Save/retry.
                    bool prepared=book.Serial!=before;
                    if(!prepared){
                        control.Execute(frame.Key,new(EditKind.Undo));
                        book.Native(session.Doc.LastEntryR6);
                        if(request.Action!=EditKind.Add)
                            control.SelectAt(session.Doc.View.Key,false,index);
                    }
                    if(writingCoord110&&coords110 is {Input:null} card)
                        coords110=card with{Key=session.Doc.View.Key,Serial=book.Serial,A=prepared?precise??card.A:card.A};
                    throw;
                }
            }
        }finally{RebuildRoad();}
    }
    void RebuildRoad(){
        CloseCoord110();
        CloseArrowMenu();
        if(fillStart108!=null&&!fillCover108.IsVisible)ClearFill108();
        var tick=road.Tick;
        try{
            var data=new PerspectiveData(session);
            road.Data=data;AttachPaths();
            road.Tick=tick;
            if(roadGrab is {Button:MouseButton.Right} held){
                if(held.Key.Document==data.Frame.Key.Document)
                    roadGrab=held with{Key=data.Frame.Key,Plane=road.Plane};
                else DropRoadGrab();
            }
            Redraw();
        }catch(Exception ex){
            StopClock();DropRoadGrab();RoadReport("透视刷新失败，请保存后重新打开 · "+ex.Message,true);
        }
    }
    bool CanEditRoad=>(!Rolling||dragEventR2)&&CanPreviewRoad;
    bool CanPreviewRoad=>roadEditing&&ViewingRoad&&!modal&&!closed&&(IsActive||finishingCoord110)&&
        road.Data!.Frame.Key==session.Doc.View.Key&&displayed==session.Doc.View.Key;
    void ChangeRoadTool(string id)=>ActivateRoadTool(id,-1);
    void ActivateRoadTool(string id,int detail){
        LeaveFieldR5();
        if(fillStart108!=null)ClearFill108();
        CloseArrowMenu();
        if(id=="grid"){
            road.ShowLines=!road.ShowLines;RefreshRoad();
            return;
        }
        if(id=="place")id=lastRoadBrush;
        if(id=="ex-toggle"){
            exEnabled=!exEnabled;
            RefreshRoad();
            return;
        }
        upDirection=downDirection=1;
        if(id is "air" or "down"&&detail is >=0 and <=2)SetArrow(id,detail);
        if(id=="down"||brushes.ContainsKey(id)||IsPath(id)){
            lastRoadBrush=id;
            if(IsSky(id))road.Air=true;
        }
        batchArmed81=null;
        if(id!="select")road.RangeTickR7=null;
        EndPath();ClearBrushHover();roadTool=id;RefreshRoad();
    }
    void RoadCommand(string key){
        if(key=="ex-toggle"&&Rolling&&!RoadCaptured&&ViewingRoad&&!modal&&!closed&&IsActive&&SelectedEx()==null){
            ChangeRoadTool(key);road.Focus();return;
        }
        if(RoadCaptured&&!ChoosingWheel||!CanEditRoad)return;
        RefreshRoadContext();
        try{
            var doc=session.Doc;
            var frame=doc.View;
            if(key is not ("copy-batch81" or "cut-batch81" or "save"))batchArmed81=null;
            switch(key){
                case "ex-toggle":ToggleToolbarEx();break;
                case "copy-batch81":case "cut-batch81":ArmBatch81(key=="copy-batch81");break;
                case "mirror":MirrorSelection813();break;
                case "select-all81":
                    if(roadTool=="select"&&!RoadCaptured&&!Rolling){
                        CloseCoord110();ResetPile();SelectTime81(new(0,(long)DeskMotion.Limit));
                    }
                    break;
                case "join-step81":case "join-guide81":JoinSlides81(key=="join-guide81");break;
                case "delete":{
                    if(road.RangeTickR7!=null){RoadReport("请先选定结束拍，或用 Esc 取消起点。");break;}
                    if(BlockDeleteR7){RoadReport("请先显示 AIR 层。",true);break;}
                    // Dismiss a secondary tool before deleting its owner.
                    if(skyMenu109!=null||widthMenu110!=null){CloseArrowMenu();break;}
                    if(sliceTick!=null){ClearSlice();RefreshRoad();break;}
                    if(DeleteBatchR7()||DeleteAction()||DeletePartsR5())break;
                    if(road.Marked.Count!=0){
                        if(StageRouter.Control.Selection.Length!=0){RoadReport("请分开选择线稿和原谱音符。",true);break;}
                        PathSave("edit",[],road.Marked.ToArray());break;
                    }
                    int count=StageRouter.Control.Selection.Length;
                    if(count==0){RoadReport("请先左击音符或拖动框选。");break;}
                    if(StageRouter.Control.Selection.Any(i=>frame.Items[i].Reference==null)){
                        RoadReport("选区包含只读记录，已保留整个选区。",true);break;
                    }
                    StageCommit(new(EditKind.Delete),frame.Key);
                    RoadReport($"已删除 {count} 个音符  ·  {PlayHint("history.undo")} 撤销");
                    break;
                }
                case "save":SaveStage();Redraw();RoadReport(SavedText());break;
                case "undo":case "redo":HistoryStep(key=="undo");break;
                case "minus":case "plus":
                    if(!widthInput.IsVisible)break;
                    int next=StepWidth813(key=="plus"?1:-1);
                    if(next==ShownWidth81)break;
                    if(ApplySelectedWidth81(next))break;
                    Configure(next,session.Divisions,session.Kind);roadWidth=next;SyncNumbers();RefreshRoadTools();RefreshBrushHover();break;
                case "turn":
                    if(SelectedArrow() is {} arrow){
                        CloseArrowMenu();TurnArrow(arrow,(ArrowGlyph.Side(arrow.Pen)+1)%3);break;
                    }
                    if(StageRouter.Control.Selection is [var index]&&frame.Items[index].Reference?.Short is {} shape){
                        Variant[] options=shape.Type switch{
                            2=>[Variant.ExUp,Variant.ExDown,Variant.ExLeft,Variant.ExRight,Variant.ExCentre,Variant.ExRotateLeft,Variant.ExRotateRight,Variant.ExInOut],
                            3 when shape.Kind!=Variant.Flick=>[Variant.FlickAuto,Variant.FlickLeft,Variant.FlickRight],
                            _=>[]
                        };
                        if(options.Length>0)StageCommit(new(EditKind.Turn,Kind:options[(Array.IndexOf(options,shape.Kind)+1)%options.Length]),frame.Key);
                    }
                    break;
                case "cycle":
                    CyclePile();
                    break;
                default:ChangeRoadTool(key);break;
            }
        }catch(Exception e){
            if(key=="save")Update("未保存成功，已保留谱面。"+e.Message,true);
            else RoadReport(e.Message,true);
        }
        FocusEditor();
    }
    void BeginPointer110(object? sender,PointerPressedEventArgs e){
        if(!ViewingRoad||closed||modal||overview.Dragging)return;
        var pt=e.GetCurrentPoint(road);
        var pr=pt.Properties;
        if(RoadCaptured){e.Handled=true;return;}
        bool right=pr.PointerUpdateKind==PointerUpdateKind.RightButtonPressed;
        bool middle=pr.PointerUpdateKind==PointerUpdateKind.MiddleButtonPressed;
        bool left=pr.PointerUpdateKind==PointerUpdateKind.LeftButtonPressed;
        if(!right&&!middle&&!left)return;
        if(left&&e.KeyModifiers==KeyModifiers.None&&AirBarPress110(pt.Position)){e.Handled=true;return;}
        ClearBrushHover();
        LeaveFieldR5();moved110=e.KeyModifiers!=KeyModifiers.None;
        bool hadCard=InspectingR5;
        // The HUD is drawn in the same control as the editable perspective.
        // A note projected above the horizon is still an editable target.
        if(left&&hadCard&&pt.Position.Y<road.Plane.Horizon&&
            PickRoad(road.Plane,pt.Position,true) is {Grip:null,Hit:null,Body:null}){
            e.Handled=true;road.Focus();return;
        }
        if(middle&&Rolling){e.Handled=true;return;}
        if(left&&!roadEditing)return;
        e.Handled=true;
        try{
            if(left&&Rolling&&!dragEventR2){if(hadCard)CloseCoord110();PauseRoad();RoadReport("已暂停，重新按下可编辑。");return;}
            if(!IsActive||road.Data is not {} data)return;
            road.Focus();
            if(roadEditing)RefreshRoadContext();
            var plane=road.Plane;
            var at=pt.Position;
            if(plane.Height<160||plane.Width<300||!new Rect(road.Bounds.Size).Contains(at))return;
            if(fillStart108!=null&&(!left||e.KeyModifiers!=KeyModifiers.Shift)){
                ClearFill108();
            }
            if(right)CloseArrowMenu();
            else if(WidthPress110(e,at,left)||SkyClick109(at,left))return;
            if(right||middle){
                if(pr.IsLeftButtonPressed||(right&&pr.IsMiddleButtonPressed)||(middle&&pr.IsRightButtonPressed))return;
                if(middle&&e.KeyModifiers!=KeyModifiers.None)return;
                var (center,r)=WheelPaint.Fit(at,plane.Width,plane.Height);
                roadGrab=new(e.Pointer,right?MouseButton.Right:MouseButton.Middle,e.Timestamp,data.Frame.Key,plane,at,center,r,
                    right&&data.Frame.NativeLayers,roadTool,null,RenderScaling);
                roadWheelPending=right;
                cancelTrailR5=roadWheelPending&&sliceEdit==null&&trail is not {Pen:"slide",Nodes.Length:>=2}?trail:null;
                StartWheelR7(roadGrab);
                roadSlot=-1;
            }else{
                if(book.Error!=null&&roadTool!="select"){RoadReport(book.Error,true);return;}
                if(CanEditRoad&&!pr.IsRightButtonPressed&&!pr.IsMiddleButtonPressed&&
                   (BeginSelectionR7(e,plane,at)||e.KeyModifiers==KeyModifiers.Alt&&ReopenSlice(plane,at)))return;
                bool join=CanJoin109&&e.KeyModifiers==KeyModifiers.Control;
                bool mount=e.KeyModifiers==KeyModifiers.None&&CanMountR8&&Source109(plane,at,out _,out _,automatic:true);
                bool filling=CanEditRoad&&e.KeyModifiers==KeyModifiers.Shift&&WantsFill108(plane,at);
                bool directEnd110=roadTool=="line"&&trail==null&&sliceTick==null&&
                    e.KeyModifiers==KeyModifiers.Shift&&PathAt(plane,at) is {Shape.Pen:"line"};
                bool nodeDrag=sliceTick==null&&e.KeyModifiers==KeyModifiers.Shift&&(roadTool=="select"||directEnd110);
                if(!CanEditRoad||pr.IsRightButtonPressed||pr.IsMiddleButtonPressed||
                   e.KeyModifiers!=KeyModifiers.None&&!nodeDrag&&!filling&&!join)return;
                RoadHit? hit=null;
                string tool=directEnd110?"select":join?"sky-join109":mount?"air-mount-r8":filling?"fill108":sliceEdit?.Shape.Pen??roadTool;
                if(tool is "select" or "width"){
                    var target=PickRoadCore(plane,at,true,nodeDrag||tool=="width");
                    if(target.Grip is {} picked){
                        if(nodeDrag&&picked is {ActionTick:long hitTime,Shape.Pen:"line"}&&
                           hitTime==picked.Shape.Last&&NodePick108(plane,picked.Shape,picked.Shape.Nodes.Length-1).Contains(at))
                            picked=new(picked.Shape,picked.Shape.Nodes.Length-1,0);
                        SelectHandle(picked);pathGrip=picked;
                        bool vertex=picked.Node>=0&&picked.Shape.Pen!="line"&&picked.Shape.Nodes.Length>1;
                        tool=picked.Edge!=0||nodeDrag||vertex?"path-grip":"path-move";
                        ResizeCursor(picked.Edge!=0);
                    }else if(nodeDrag)return;
                    else if(target.Hit is {} native){
                        hit=native;
                        StagedSelection([native.Index]);
                        var row=data.Frame.Items[native.Index];
                        if(row.Reference==null){ShowCoord110(at,null,hit);RoadReport(row.Block??"原始记录受保护",true);return;}
                        if(tool=="width"&&native.Edge==0){RoadReport("请从左边或右边拖动。");return;}
                        ResizeCursor(native.Edge!=0);
                    }else if(target.Body is {} body){
                        if(road.Parts.Count<2||!road.Parts.Has(body.Id,Segment110(body,-1,at,plane)))SelectPath(body);
                        pathGrip=new(body,-1,0);tool="path-move";
                    }else tool="box";
                    if(road.Parts.Count<2&&pathGrip is {ActionTick:null} heldPart)
                        road.SelectPartR5(heldPart.Shape,Segment110(heldPart.Shape,heldPart.Node,at,plane));
                    if(hadCard){
                        if(tool=="box")CloseCoord110();
                        else ShowCoord110(at,pathGrip,hit);
                    }
                }else if(hadCard)CloseCoord110();
                if(IsSky(tool)&&!road.Air){RoadReport("请先显示 AIR 层。",true);return;}
                roadGrab=new(e.Pointer,MouseButton.Left,e.Timestamp,data.Frame.Key,plane,at,default,0,false,tool,hit,RenderScaling);
            }
            if(NoteDragR2||DrawingLength){dragSerialR2=book.Serial;lastYDragR2=at.Y;samplePlaneR2=plane;}
            e.Pointer.Capture(road);
            if(e.Pointer.Captured!=road)DropRoadGrab();
            else if(roadGrab is {Button:MouseButton.Left} g)UpdateRoadPointer(g,at,false);
            road.InvalidateVisual();
        }catch(Exception ex){DropRoadGrab();RoadReport(ex.Message,true);}
    }
    void RoadMove(object? sender,PointerEventArgs e){
        if(roadGrab==null){
            var current=e.GetCurrentPoint(road);
            if(WidthHover110(current.Position)||SkyHoverAt109(current.Position))return;
            var props=current.Properties;
            if(e.KeyModifiers==KeyModifiers.Control&&CanJoin109&&!props.IsLeftButtonPressed&&!props.IsRightButtonPressed&&!props.IsMiddleButtonPressed){
                ClearBrushHover();PreviewJoin109(road.Plane,current.Position);road.InvalidateVisual();return;
            }
            if(fillStart108!=null&&!modal&&!Rolling&&e.KeyModifiers==KeyModifiers.Shift){
                HoverFill108(road.Plane,current.Position);return;
            }
            if(props.IsLeftButtonPressed||props.IsRightButtonPressed||props.IsMiddleButtonPressed||
               e.KeyModifiers!=KeyModifiers.None||e.Pointer.Type!=PointerType.Mouse)ClearBrushHover();
            else HoverBrush(current.Position);
            return;
        }
        TrackRoad(e,false);
    }
    void RoadUp(object? sender,PointerReleasedEventArgs e){
        if(roadGrab==null)return;
        if(e.InitialPressMouseButton!=roadGrab.Button){e.Handled=true;return;}
        var at=e.GetPosition(road);
        bool edge=roadGrab.Button==MouseButton.Left&&roadTool is "select" or "width";
        TrackRoad(e,true);
        if(edge&&!RoadCaptured)HoverBrush(at);
    }
    void ContinuePointer110(PointerEventArgs e,bool release){
        var grab=roadGrab!;
        e.Handled=true;
        if(grab.Pointer!=e.Pointer||e.Timestamp<grab.Stamp)return;
        try{
            var pt=e.GetCurrentPoint(road);
            var at=pt.Position;
            var pr=pt.Properties;
            var drift110=at-grab.Start;
            if(drift110.X*drift110.X+drift110.Y*drift110.Y>=4)moved110=true;
            bool down=grab.Button switch{
                MouseButton.Left=>pr.IsLeftButtonPressed,MouseButton.Right=>pr.IsRightButtonPressed,_=>pr.IsMiddleButtonPressed
            };
            // Only the time window may change under an anchored drag.
            var projection=grab.Button==MouseButton.Right||NoteDragR2||DraggingBox||lengthScrolled?
                grab.Plane with{Start=road.Plane.Start,Range=road.Plane.Range}:grab.Plane;
            if(grab.Key!=session.Doc.View.Key||grab.Key!=road.Data?.Frame.Key||projection!=road.Plane||
               lengthScrolled&&dragSerialR2!=book.Serial||
               (Rolling&&grab.Button!=MouseButton.Right&&!NoteDragR2)||modal||closed||!IsActive||grab.Scaling!=RenderScaling||e.Pointer.Captured!=road||
               !double.IsFinite(at.X+at.Y)||!release&&!down||
               (!new Rect(road.Bounds.Size).Contains(at)&&
                !((grab.Tool is "path-move" or "path-grip" or WidthDrag110||grab.Hit is {Edge:not 0})&&at.Y>=0&&at.Y<road.Bounds.Height))){
                DropRoadGrab();return;
            }
            if(grab.Button!=MouseButton.Left){
                var d=at-grab.Start;
                if(roadWheelPending&&d.X*d.X+d.Y*d.Y<36){
                    if(release){
                        bool finish=!scrolledRightR5;
                        DropRoadGrab();
                        // The same six-DIP dead zone applies on a note and on the road.
                        // Resolve a click at the press position only after releasing capture.
                        if(!finish||!CanEditRoad||road.BatchR7||road.RangeTickR7!=null)return;
                        if(trail is {Pen:"slide",Nodes.Length:>=2}){EndPath();RefreshRoad();return;}
                        if(InspectNote110(grab.Plane,grab.Start))return;
                        if(sliceTick!=null||trail is {Pen:"slide" or "line" or "crush" or "airhold"}){
                            if(sliceTick!=null)ClearSlice();else EndPath();
                            RefreshRoad();
                        }
                    }
                    return;
                }
                roadWheelPending=false;
                if(cancelTrailR5 is {} pendingR5){
                    cancelHotR5=d.X*d.X+d.Y*d.Y>=36;
                    road.InvalidateVisual();
                    if(release)FinishCancelR5(pendingR5);
                    return;
                }
                LocateSector(grab,at,e.Timestamp,release);
                if(release)ReleaseWheelR7(at);
                else road.InvalidateVisual();
                return;
            }
            if(!CanEditRoad){DropRoadGrab();return;}
            if(grab.Tool is "mark-r7" or "toggle-r7" or "plain-r7"){TrackSelectionR7(grab,at,release,e.Timestamp);return;}
            if(release&&!Rolling&&!moved110&&grab.Button==MouseButton.Left&&roadTool=="select"&&
                (grab.Tool is "path-grip" or "path-move"||grab.Hit is {Direct:true})){
                var pin=pathGrip;
                DropRoadGrab();
                if(road.Parts.Count>1&&pin!=null)SelectPath(pin.Shape);
                ShowCoord110(grab.Start,pin,grab.Hit);
                return;
            }
            UpdateRoadPointer(grab,at,release);
        }catch(Exception ex){DropRoadGrab();RoadReport(ex.Message,true);}
    }
    void UpdateRoadPointer(RoadGrab grab,Point at,bool release){
        var plane=grab.Plane;
        var data=road.Data!;
        if(grab.Tool is "place-batch81" or "move-batch81"){UpdateBatch81(grab,at,release);return;}
        if(grab.Tool==WidthDrag110){UpdateWidth110(at,release);return;}
        if(grab.Tool=="sky-join109"){JoinGesture109(grab,at,release);return;}
        if(grab.Tool=="air-mount-r8"){MountGestureR8(grab,release);return;}
        if(grab.Tool=="fill108"){DragFill108(plane,at,release);return;}
        if(grab.Tool is "path-move" or "path-grip"){PathDrag(grab,at,release);return;}
        var sized=DrawWidth81(grab,at);
        if(grab.Hit==null&&UsesArrow(grab.Tool)){ArrowGesture(grab,at,release);return;}
        if(IsPath(grab.Tool)){DrawGesture(grab,at,release);return;}
        if(grab.Tool=="box"){
            roadBox=at;road.InvalidateVisual();
            if(!release)return;
            var current=road.Plane;
            DropRoadGrab();ResetPile();
            if(current.Start!=plane.Start){
                SelectScrolledBox(ChartBox.Between(grab,current,at));return;
            }
            var rect=new Rect(grab.Start,at).Normalize();
            var indices=new List<int>();
            if((rect.Width>=3||rect.Height>=3)&&data.Chart is {} chart){
                for(int i=chart.First(plane.Start),end=chart.First(Math.BitIncrement(plane.Far));i<end;i++){
                    int j=data.ByTime[i];
                    var n=data.VisibleNodeR6(j);
                    if(!road.Air&&n.Elevated)continue;
                    if(AirDiagonal.Physical(plane,data,n,j,out var diagonal)){
                        if(diagonal.Intersects(rect))indices.Add(j);
                        continue;
                    }
                    if(PerspectiveGeometry.TryProject(plane,n,out var b)&&b.Bottom>=rect.Top&&b.Top<=rect.Bottom&&
                       b.Right>rect.Left&&b.Left<rect.Right)indices.Add(j);
                }
            }
            StagedSelection([..indices]);BoxPaths(plane,rect);return;
        }
        Request? request=null;
        Shape? after=null;
        PenNode? exact91=null;
        int offsetOnly91=-1;
        movedLeft91=null;
        if(grab.Hit is {} hit){
            var original=data.Frame.Items[hit.Index].Reference!.Short;
            if(Math.Abs(book.LanesR6.GetValueOrDefault(hit.Index).Units)>=1_000_000){
                // A signed edit can have any in-range native anchor. Measure
                // displacement in the visible lanes, even at a parked edge.
                var (step91,dt91)=DragDelta(grab,at,original.Tick,hit.Node.Elevated?hit.Node.Height:0,original.Tick);
                double left91=data.LaneXR6(hit.Index);
                int width91=original.Width;
                double low91=Math.Min(left91,Math.Ceiling(road.GridLeft108));
                double high91=Math.Max(left91+width91,Math.Floor(road.GridRight108));
                if(hit.Edge==0)left91=Math.Clamp(left91+step91,low91,high91-width91);
                else if(hit.Edge<0){
                    double right91=left91+width91;
                    left91=Math.Clamp(left91+step91,Math.Max(low91,right91-16),right91-1);
                    width91=(int)(right91-left91);
                }else width91=Math.Clamp(width91+step91,1,(int)Math.Min(16,high91-left91));
                int anchor91=Math.Min(original.X,16-width91);
                exact91=new PenNode(original.Tick+dt91,anchor91,width91){CenterX=left91+width91*.5};
                movedLeft91=left91;
                after=original with{Tick=original.Tick+dt91,X=anchor91,Width=width91};
                request=SetShort110(original,anchor91,width91,after.Tick);
            }else if(hit.Edge!=0){
                var (dx,dt)=DragDelta(grab,at,original.Tick,hit.Node.Elevated?hit.Node.Height:0,original.Tick);
                double actual=data.LaneXR6(hit.Index);
                if(Math.Floor(actual)!=original.X)actual=original.X;
                var (x,width)=PerspectiveGeometry.ResizeAnchorR6(actual,original.Width,hit.Edge,dx);
                request=new Request(EditKind.Width,Ticks:dt,Width:width){FixedRight=hit.Edge<0};
                after=original with{X=x,Width=width,Tick=original.Tick+dt};
            }else if(LiveMoveR2(grab,at,hit,out var target)){
                request=new(EditKind.Move,target.Tick-original.Tick,target.Lane-original.X);
                after=original with{Tick=target.Tick,X=target.Lane};
            }
            if(original==after&&exact91 is {} site91&&book.NeedsOffsetR6(hit.Index,site91,out _))offsetOnly91=hit.Index;
            else if(original==after){
                roadGhost=null;if(release)DropRoadGrab();RefreshRoadTools();road.InvalidateVisual();return;
            }
        }else if(sized is {} node81&&StageBrush(grab.Tool,out var kind81)){
            after=new(kind81,node81.Tick,node81.X,node81.Width);
            request=new(EditKind.Add,node81.Tick,node81.X,node81.Width,kind81);
        }else Spot(plane,data,at,grab.Tool,out after,out request);
        if(request==null||after==null){
            roadGhost=null;road.InvalidateVisual();
            if(release)DropRoadGrab();
            RoadReport(release?"落点超出可写范围，已取消。":"指针超出可写范围，松开将取消。",true);return;
        }
        var visibleLeft=GhostLaneR6(after.X,after.Width);
        if((grab.Hit is not {} movedSource||data.LaneXR6(movedSource.Index)!=visibleLeft||movedSource.Node.Width!=after.Width)&&
           road.Grid91.X(visibleLeft+after.Width*.5,after.Width) is {} outside){
            roadGhost=null;road.InvalidateVisual();
            if(release)DropRoadGrab();
            RoadReport(outside,true);return;
        }
        if(offsetOnly91>=0&&exact91 is {} adjusted91){
            roadGhost=(after.Tick,after.X,after.Width,after.Kind,true);
            road.InvalidateVisual();
            if(!release)return;
            DropRoadGrab();
            if(session.Doc.View.Key!=grab.Key||!CanEditRoad||!book.NeedsOffsetR6(offsetOnly91,adjusted91,out var part91))return;
            if(session.HasUnsaved||checkpoint.StorageFault)checkpoint.Flush();
            SaveFollowR8(FollowShortR8(offsetOnly91,adjusted91),part91,null);
            AttachPaths();RefreshRoadTools();road.InvalidateVisual();
            if(InspectingR5&&grab.Hit is {} picked91)
                ShowCoord110(at,null,picked91 with{Node=road.Data!.VisibleNodeR6(offsetOnly91)});
            return;
        }
        var available=PlacementR8(grab.Key,request);
        roadGhost=(after.Tick,after.X,after.Width,after.Kind,available.Enabled);
        road.InvalidateVisual();
        if(!available.Enabled)RoadReport(available.Reason,true);
        else if(!checkpoint.StorageFault)stageReadout.Text="";
        if(!release)return;
        string? rejected=available.Enabled?null:stageReadout.Text;
        DropRoadGrab();
        if(rejected!=null)RoadReport(rejected,true);
        if(available.Enabled){
            bool keep=InspectingR5&&grab.Hit!=null;
            StageCommit(request,grab.Key,exact91);
            if(keep&&grab.Hit is {} source&&StageRouter.Control.Selection is [var row]&&row==source.Index){
                var updated=road.Data!.VisibleNodeR6(row);
                ShowCoord110(at,null,source with{Node=updated});
            }
        }
    }
    // Keep the original screen-space hit tests until the viewport moves.
    // Across views compare both corners in chart coordinates, without snapping
    // or clamping to 16 lanes. Reversing a scroll can shrink the same box.
    readonly record struct ChartBox(double From,double To,double Left,double Right){
        static (double Tick,double Lane) Corner(SightPlane p,Point at){
            double t=PerspectiveGeometry.AtY(p,at.Y,0);
            double x=8+(at.X-p.Width*.5)*16/(p.Across*p.Scale(t));
            return (Math.Round(t,8),Math.Round(x,8));
        }
        internal static ChartBox Between(RoadGrab grab,SightPlane p,Point at){
            var a=Corner(grab.Plane,grab.Start);
            var b=Corner(p,at);
            return new(Math.Min(a.Tick,b.Tick),Math.Max(a.Tick,b.Tick),
                       Math.Min(a.Lane,b.Lane),Math.Max(a.Lane,b.Lane));
        }
        internal bool Hits(double x,double width)=>width>0?x+width>Left&&x<Right:x>=Left&&x<=Right;
        internal void Paint(DrawingContext dc,SightPlane p){
            double lo=Math.Max(From,p.Start),hi=Math.Min(To,p.Far);
            if(lo>hi)return;
            dc.DrawGeometry(RoadZone,RoadGood,PreviewSurface.Quad(
                p.Project(lo,Left),p.Project(hi,Left),p.Project(hi,Right),p.Project(lo,Right)));
        }
    }
    void SelectScrolledBox(ChartBox box){
        var data=road.Data!;
        var indices=new List<int>();
        if(data.Chart is {} chart){
            for(int i=chart.First(box.From),end=chart.First(Math.BitIncrement(box.To));i<end;i++){
                int j=data.ByTime[i];
                var n=data.VisibleNodeR6(j);
                if((road.Air||!n.Elevated)&&box.Hits(n.X,n.Width))indices.Add(j);
            }
        }
        StagedSelection([..indices]);
        data.PathTimes815.Collect(box.From,box.To,pickCandidates815);
        foreach(var v in pickCandidates815){
            if(v.Sky&&!road.Air)continue;
            int first=SkyChange109.LowerBound(v.Nodes,(long)Math.Ceiling(box.From));
            for(int k=first;k<v.Nodes.Length&&v.Nodes[k].Tick<=box.To;k++){
                var n=v.Nodes[k];
                if(!box.Hits(n.LaneX,n.Width))continue;
                road.Marked.Add(v.Id);break;
            }
        }
        FinishBoxSelection();
    }
    void RoadOverlay(DrawingContext dc,SightPlane p){
        if(batchGhost81 is {} ghost){PaintBatch81(dc,p,ghost);return;}
        if(fillStart108!=null||roadGrab?.Tool=="fill108"){
            DrawFill108(dc,p);return;
        }
        if(widthMenu110!=null){PaintSkyMenu109(dc);PaintWidth110(dc);return;}
        if(PaintSkyMenu109(dc))return;
        DrawRangeR7(dc,p);
        PaintSnapR2(dc,p);
        PaintPathOverlay(dc,p);
        DrawHoldEndsR2(dc,p);
        if(roadGrab is not {} g){PaintBrushHover(dc,p);return;}
        if(RoadWheel){
            if(cancelTrailR5!=null){WheelPaint.CancelR5(dc,g.Start,p.Width,p.Height,cancelHotR5);return;}
            PaintBranches(dc,g);
        }else if(roadBox is {} end){
            if(p.Start==g.Plane.Start)dc.DrawRectangle(RoadZone,RoadGood,new Rect(g.Start,end).Normalize());
            else ChartBox.Between(g,p,end).Paint(dc,p);
        }
        else if(roadGhost is {} shape){
            double height=shape.Kind==Variant.AirUC?8:0;
            double lane=GhostLaneR6(shape.X,shape.Width);
            var a=p.Project(shape.Tick,lane,height);
            var b=p.Project(shape.Tick,lane+shape.Width,height);
            var left=p.Project(shape.Tick,0,height);
            var right=p.Project(shape.Tick,16,height);
            var line=shape.Valid?RoadGood:RoadBad;
            dc.DrawLine(line,left,right);
            if(height!=0){
                double mid=lane+shape.Width*.5;
                dc.DrawLine(line,p.Project(shape.Tick,mid,height),p.Project(shape.Tick,mid));
            }
            double h=height==0?p.GroundHeight(p.Scale(shape.Tick)):p.AirHeight(p.Scale(shape.Tick));
            var target=new Rect(a.X,a.Y-(height==0?h*.5:h),Math.Max(1,b.X-a.X),h);
            if(height!=0)target=p.AirRect(a.X,a.Y,target.Width,p.Scale(shape.Tick));
            using var cap91=dc.PushTransform(height!=0?Matrix.Identity:p.FaceTransform91(p.Scale(shape.Tick),ref target));
            if(shape.Valid)using(dc.PushOpacity(.8)){
                if(height!=0){
                    int side=g.Hit is {} picked?ArrowGlyph.Side(road.Data?.ArrowDirectionR7(picked.Index)):1;
                    if(AirDiagonal.Build(p,shape.Tick,lane,shape.Width,8,side,true,out var arrow))
                        (arrow with{Inverted=g.Hit is {} current&&road.Data?.ArrowInvertedR8(current.Index)==true}).Paint(dc,false,road.ArrowPreviewTime(p));
                }else NoteSkin.Draw(dc,shape.Kind,shape.Width,target);
            }
            dc.DrawRectangle(shape.Valid?null:RoadZone,line,target,3,3);
        }
    }
}
