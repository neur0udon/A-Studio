using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using System.Diagnostics;
using System.Globalization;
namespace AStudio;
internal sealed partial class DesktopWindow
{

    readonly PreviewSurface road=new();
    readonly Slider scrub=new(){Minimum=0,Maximum=1,SmallChange=1,LargeChange=480,IsSnapToTickEnabled=false,Height=31,MinHeight=20,
        Margin=new Thickness(6,0,6,0),VerticalAlignment=VerticalAlignment.Center,Focusable=false};
    readonly TextBlock stageTime=Label("",12,Mint),stageReadout=Label("",12,Soft);
    readonly TextBox delayInput=new(){Text="0",FontSize=12,Width=60,Height=28,MinHeight=26,MaxLength=8,
        VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center,
        Padding=new Thickness(2,1),TextAlignment=TextAlignment.Center};
    readonly DeskAudio audio=new();
    readonly DispatcherTimer watchdog=new(){Interval=TimeSpan.FromMilliseconds(16)};
    static readonly double[] rates=[.25,.5,.75,1];
    int speedIndex=3;
    long started,lastRefresh,lastRender,lastRequested;
    double onPlay,delay;
    bool settingScrub,playing,queued,loadingSong;
    int songId;
    string? songName;
    Action<TimeSpan> frameCallback=null!;
    long frameCycle813;
    bool secondRequest813;
    PerspectiveData? flatData;
    bool ViewingRoad=>road.Data!=null;
    bool Rolling=>playing;
    double? savedPosition;
    double savedOrigin,savedRange;
    long? savedLanding;
    ChartPoint? savedAnchor;
    PerspectiveData? Now=>road.Data??flatData;
    double PlayPosition=>ViewingRoad?road.Tick:canvas.PlaybackTick??flatData?.Original??session.Origin;
    double MaxTick(PerspectiveData data)=>Math.Min(DeskMotion.Limit,Math.Max(data.EndTick,
        audio.Loaded?data.Timing.Tick(Math.Max(0,audio.DurationSeconds+delay)):0));
    Button PlaybackButton(string id,string title,string hint,double w=0){
        var b=Make(id,title,hint);
        b.Focusable=false;b.Padding=new Thickness(5,1);b.Height=28;
        if(w>0)b.Width=w;
        return b;
    }
    readonly TextBlock scrollValue=new(){
        Width=46,VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center,
        FontSize=13,FontWeight=FontWeight.SemiBold,Foreground=Mint
    };
    Control PlaybackBar(){
        var header=new Grid{ColumnDefinitions=new("Auto,*,Auto"),VerticalAlignment=VerticalAlignment.Center};
        var actions=Row(3);
        actions.Children.Add(PlaybackButton("stage-play","▶ 播放","从当前位置播放，再点一次原地暂停。",65));
        actions.Children.Add(PlaybackButton("stage-speed","1×","切换播放倍率。变速时音高也会改变。",56));
        actions.Children.Add(Rule());
        actions.Children.Add(Label("流速",12,Soft));
        actions.Children.Add(PlaybackButton("flow-minus","−","减慢流速，显示更多拍，每次 0.25",27));
        actions.Children.Add(scrollValue);
        Avalonia.Automation.AutomationProperties.SetName(scrollValue,"谱面流速");
        actions.Children.Add(PlaybackButton("flow-plus","＋","加快流速，拉开音符间距，每次 0.25",27));
        header.Children.Add(actions);
        var messages=new DockPanel{Margin=new Thickness(12,0,10,0),ClipToBounds=true};
        foreach(var key in new[]{"rescue","save-current"}){
            var control=buttons[key];
            DockPanel.SetDock(control,Dock.Right);
            messages.Children.Add(control);
        }
        stageReadout.TextAlignment=TextAlignment.Center;
        stageReadout.PropertyChanged+=(_,e)=>{
            if(e.Property==TextBlock.TextProperty)
                ToolTip.SetTip(stageReadout,string.IsNullOrEmpty(stageReadout.Text)?null:stageReadout.Text);
        };
        messages.Children.Add(stageReadout);
        Grid.SetColumn(messages,1);header.Children.Add(messages);
        var controls=Row(4);
        controls.Children.Add(TimingButton81());
        controls.Children.Add(VolumeButton81());
        controls.Children.Add(PlaybackButton("hit-sound","按键音 关","仅播放过判定线时发声。同一时刻的音符合为一次，编辑和拖动进度条不发声。",78));
        if(store.AllowInbox)
            controls.Children.Add(PlaybackButton("my-sheets","打开谱面","选曲新建工程、导入副本或继续编辑已有谱面。",78));
        controls.Children.Add(Label("Offset",12,Soft));
        Avalonia.Automation.AutomationProperties.SetName(delayInput,"音乐延迟，单位毫秒");
        controls.Children.Add(delayInput);controls.Children.Add(Label("ms",11,Soft));
        // Keep the recovery message and both save actions accessible at minimum width.
        void FitRecovery81(){
            var rescue=buttons["rescue"];var current=buttons["save-current"];
            bool compact=(rescue.IsVisible||current.IsVisible)&&header.Bounds.Width<1060;
            rescue.Content=compact?"救援":"救援副本";current.Content=compact?"存当前":"仅存当前稿";
            rescue.Margin=new Thickness(compact?4:12,0,0,0);
            current.Margin=new Thickness(compact?4:10,0,0,0);
            controls.Spacing=compact?2:4;
            messages.Margin=compact?new Thickness(4,0):new Thickness(12,0,10,0);
        }
        header.SizeChanged+=(_,_)=>FitRecovery81();
        foreach(var key in new[]{"rescue","save-current"})
            buttons[key].PropertyChanged+=(_,e)=>{if(e.Property==IsVisibleProperty)FitRecovery81();};
        Grid.SetColumn(controls,2);header.Children.Add(controls);
        delayInput.GotFocus+=(_,_)=>{if(Rolling)PauseRoad();};
        delayInput.LostFocus+=(_,_)=>ApplyDelay();
        delayInput.KeyDown+=(_,e)=>{
            if(e.Key is not (Key.Enter or Key.Escape))return;
            e.Handled=true;
            if(e.Key==Key.Enter)ApplyDelay();else ResetDelay();
            FocusEditor();
        };
        return Band(header,10,4);
    }
    void FocusEditor(){if(IsActive){if(ViewingRoad)road.Focus();else canvas.Focus();}}
    void ResetDelay()=>delayInput.Text=(delay*1000).ToString("0",CultureInfo.InvariantCulture);
    void ApplyDelay(){
        if(closed)return;
        if(int.TryParse(delayInput.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int ms)&&
           ms is >=-3600000 and <=3600000){
            UpdateOffset813(ms);
            if(Now is {} data){
                double t=Math.Min(PlayPosition,MaxTick(data));
                if(PlayPosition!=t)TransportFrame(t,true);
                UpdateDisplay(data,t);
                if(ViewingRoad)SyncOverview(data);
            }
        }
        ResetDelay();
    }
    void AudioExtentR2(){
        if(Now is {} current&&PlayPosition>MaxTick(current))
            TransportFrame(MaxTick(current),true);
        RefreshTransport();
    }
    void ForgetSong(){
        songId++;loadingSong=false;songName=null;
        audio.Unload();sound813=new(0,null,null);pendingSound813=false;
        session.ProjectOffset813=null;delay=0;ResetDelay();
    }
    Task LoadSong(string path)=>LoadBound813(sound813,path);
    static async Task<string?> PickSongFile(Window owner){
        var selection=await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{
            Title="选择本地音乐",AllowMultiple=false,
            FileTypeFilter=[new FilePickerFileType("WAV / MP3"){Patterns=["*.wav","*.mp3"]}]
        });
        if(selection.Count==0)return null;
        using var file=selection[0];
        return file.TryGetLocalPath()??throw new InvalidDataException("请选择本地 MP3 或 WAV 文件。");
    }
    void TransportWarning(string message){
        if(ViewingRoad)RoadReport(message,true);
        else{status.Text=message;status.Foreground=Amber;}
    }
    Control WithPreview(Control project){
        var view=new Grid{RowDefinitions=new("Auto,Auto,Auto,*,Auto"),Background=Ink};
        view.Children.Add(project);
        var head=new Grid{ColumnDefinitions=new("Auto,*,Auto"),RowDefinitions=new("Auto,Auto")};
        var right=Row(5);
        right.Children.Add(PlaybackButton("stage-grid","网格 开","编辑和播放时均可切换。关闭后每两小节显示一条暗金细线，吸附不变。"));
        right.Children.Add(LaneGroups());
        right.Children.Add(SkyButton108());
        right.Children.Add(PlaybackButton("stage-air","AIR 开","显示或隐藏空中记录与轨迹。"));
        Grid.SetColumn(right,2);head.Children.Add(right);
        var top=Row(4);
        AddNumbers(top);
        head.Children.Add(top);
        var nav=Band(head,10,3);Grid.SetRow(nav,1);view.Children.Add(nav);
        var editRow=new Grid{ColumnDefinitions=new("Auto,Auto,*")};
        head.Children.Add(editRow);
        editRow.Children.Add(MakeRoadTools());
        stageTime.FontFamily=EditorFonts.Family;
        stageTime.FontSize=13;stageTime.MinWidth=154;
        stageTime.TextAlignment=TextAlignment.Center;
        stageTime.Margin=new Thickness(8,0,0,0);
        Avalonia.Automation.AutomationProperties.SetName(stageTime,"播放时间与当前 tick");
        Avalonia.Automation.AutomationProperties.SetName(scrub,"谱面播放位置");
        Grid.SetColumn(stageTime,1);editRow.Children.Add(stageTime);
        scrub.TemplateApplied+=(_,e)=>{
            if(e.NameScope.Find("PART_Track") is Track track&&track.Parent is Grid host){
                host.RowDefinitions=new RowDefinitions("*,20,*");
                Grid.SetRow(track,1);
            }
        };
        Grid.SetColumn(scrub,2);editRow.Children.Add(scrub);
        void ReflowTools(double width){
            // Below 1280 DIPs keep the scrubber and edit buttons on a
            // single full-width row. The clock may grow for long tracks.
            bool wide=width>=1280;
            Grid.SetColumn(editRow,wide?1:0);Grid.SetColumnSpan(editRow,wide?1:3);
            Grid.SetRow(editRow,wide?0:1);
            editRow.Margin=wide?new Thickness(12,0,6,0):new Thickness(0,4,0,0);
            roadTools.Padding=wide?new Thickness(12,0,0,0):new Thickness(0);
            roadTools.BorderThickness=wide?new Thickness(1,0,0,0):new Thickness(0);
        }
        ReflowTools(Width);
        view.SizeChanged+=(_,e)=>ReflowTools(e.NewSize.Width);
        Grid.SetRow(overview,2);view.Children.Add(overview);
        Grid.SetRow(road,3);view.Children.Add(road);
        AddSkySettings108(view);
        AddFill108(view);
        AddCoordinates110(view);
        var strip=PlaybackBar();Grid.SetRow(strip,4);view.Children.Add(strip);
        AddTimingPanel81(view);AddVolume81(view);
        scrub.ValueChanged+=(_,e)=>{
            if(!RoadCaptured&&!settingScrub&&!closed&&!modal&&!overview.Dragging&&!canvas.WheelEngaged&&
               !session.Router.Captured&&session.Viewing==null&&session.Router.Control.Pattern==null&&patternBar?.IsVisible!=true)
                Safe(()=>SeekRoad(Math.Round(e.NewValue,MidpointRounding.AwayFromZero)));
        };
        road.Scrolled=e=>{
            double change=e.Delta.Y;
            if(e.KeyModifiers.HasFlag(KeyModifiers.Control)||overview.Dragging||modal||closed||
               !double.IsFinite(change)||change==0||road.Data is not {} data)return;
            bool stretch=CanScrollLength;
            if(stretch){
                if(!LengthPointer(e))return;
            }else if(RoadCaptured&&!ChoosingWheel&&!DraggingBox)return;
            if(ChoosingWheel)scrolledRightR5=true;
            if(Rolling||!ReferenceEquals(wheelView,data)||wheelParts!=data.Divisions||wheelAt!=road.Tick||
               (wheelDebt!=0&&Math.Sign(change)!=Math.Sign(wheelDebt)))wheelDebt=0;
            wheelView=data;wheelParts=data.Divisions;wheelAt=road.Tick;
            // A detent is 1. Some mice aggregate lines, some trackpads send
            // fractional deltas. Never turn one vertical event into a page jump.
            if(Math.Abs(change)>=1)wheelDebt=Math.Sign(change);
            else wheelDebt+=change;
            if(Math.Abs(wheelDebt)<1-1e-9){
                // Pause on the first trackpad delta without rounding a tiny
                // motion up to a whole beat. Keep the residual for next time.
                if(Rolling)SeekRoad(road.Tick);
                return;
            }
            int direction=Math.Sign(wheelDebt);
            wheelDebt-=direction;
            if(Math.Abs(wheelDebt)<1e-9)wheelDebt=0;
            var next=PerspectiveData.GridStep(data.Time,road.Tick,direction,data.Divisions,MaxTick(data));
            if(next==road.Tick){wheelDebt=0;if(!Rolling)return;}
            SeekRoad(next);
            wheelAt=road.Tick;
            if(stretch)RefreshLength(e);
        };
        road.Pick=SeekRoad;
        watchdog.Tick+=(_,_)=>WatchFrame813();
        session.ChangedDocument+=()=>{
            if(target932!=null)Unbind932();
            wheelView=null;wheelDebt=0;startMark=null;hits.Reset();StopClock();ForgetSong();flatData=null;ClearMark();
            if(!openingPack813)RestoreSound813();
        };
        Closed+=(_,_)=>{StopClock();songId++;audio.Dispose();road.Data=null;flatData=null;};
        return view;
    }
    double VisibleStart(){
        bool Visible(double t)=>t>=session.Origin&&t<=session.Origin+session.Range;
        if(canvas.PlaybackTick is {} play&&Visible(play))return play;
        var t=session.HasLanding?session.NavigationTick:session.Pin?.Tick;
        if(t.HasValue&&Visible(t.Value))return t.Value;
        var rows=session.Doc.View.Items;
        long first=long.MaxValue;
        foreach(int i in session.Router.Control.Selection){
            if((uint)i<rows.Length&&Visible(rows[i].Tick))first=Math.Min(first,rows[i].Tick);
        }
        return first==long.MaxValue?Math.Round(session.Origin):first;
    }
    double? offlineEnd;
    RevisionKey? offlineKey;
    double IdleEnd(){
        var f=session.Doc.View;
        if(offlineEnd==null||offlineKey!=f.Key){
            long last=0;
            foreach(var row in f.Items)last=Math.Max(last,row.Tick);
            offlineEnd=last+960;offlineKey=f.Key;
        }
        return Math.Min(DeskMotion.Limit,Math.Max(offlineEnd.Value,session.Origin+session.Range));
    }
    void ClearMark(){
        savedPosition=null;canvas.PlaybackTick=null;
        overview.PlaybackTick=null;overview.PlaybackEnd=null;canvas.InMotion=false;
    }
    void FlatMark(double tick,bool follow){
        if(follow)session.Origin=Math.Clamp(tick-session.Range/3,0,DeskMotion.Limit-session.Range);
        canvas.PlaybackTick=overview.PlaybackTick=savedPosition=tick;
        overview.PlaybackEnd=Rolling&&flatData!=null?Math.Min(DeskMotion.Limit,MaxTick(flatData)+session.Range*2/3):null;
        canvas.InMotion=Rolling;
        savedOrigin=session.Origin;savedRange=session.Range;
        savedLanding=session.NavigationTick;savedAnchor=session.Pin;
        canvas.InvalidateVisual();overview.InvalidateVisual();
    }
    void RefreshFlat(){
        if(ViewingRoad)return;
        if(flatData is {} d&&d.Frame.Key!=session.Doc.View.Key){
            StopClock();flatData=null;
        }
        if(!Rolling&&savedPosition.HasValue&&
           (savedOrigin!=session.Origin||savedRange!=session.Range||savedLanding!=session.NavigationTick||savedAnchor!=session.Pin)){
            ClearMark();flatData=null;
        }
        RefreshTransport();
    }
    void UpdateDisplay(PerspectiveData? data,double t){
        double end=data==null?IdleEnd():MaxTick(data);
        double seconds=Math.Round(data?.Timing.Seconds(t)??0,2,MidpointRounding.AwayFromZero);
        string clock=data==null?"":seconds<360000?$"{(int)(seconds/60):D2}:{seconds%60:00.00}  ·  ":$"{seconds:0.#} s  ·  ";
        stageTime.Text=$"{clock}{Math.Round(t,MidpointRounding.AwayFromZero):0} t";
        settingScrub=true;
        try{
            scrub.Maximum=Math.Max(1,Math.Max(t,end));
            scrub.Value=t;
        }finally{settingScrub=false;}
    }
    void RefreshTransport(){
        if(closed)return;
        bool enabled=!loadingSong&&!overview.Dragging&&!canvas.WheelEngaged&&
            !session.Router.Captured&&session.Router.Control.Pattern==null&&patternBar?.IsVisible!=true&&session.Viewing==null;
        void Light(string id,bool active){
            var b=buttons[id];b.Background=active?Mint:ButtonBlue;b.Foreground=active?Ink:Text;
        }
        var play=buttons["stage-play"];
        play.Content=Rolling?"Ⅱ 暂停":"▶ 播放";
        Light("stage-play",true);
        play.IsEnabled=scrub.IsEnabled=enabled;
        buttons["stage-speed"].Content=rates[speedIndex].ToString("0.##",CultureInfo.InvariantCulture)+"×";
        PaintHitButton();buttons["hit-sound"].IsEnabled=enabled;
        buttons["flow-minus"].IsEnabled=enabled&&road.SpeedSteps>1;
        buttons["flow-plus"].IsEnabled=enabled&&road.SpeedSteps<60;
        scrollValue.Text=(road.SpeedSteps*.25).ToString("0.00",CultureInfo.InvariantCulture);
        UpdateDisplay(Now,ViewingRoad?road.Tick:VisibleStart());
        if(road.Data is {} active)SyncOverview(active);
    }
    void EnterRoad(){
        if(ViewingRoad||modal||closed)return;
        session.RequireReady();
        if(session.Router.Control.Pattern!=null||patternBar?.IsVisible==true||session.Viewing!=null)
            throw new InvalidOperationException("请先完成或取消当前编辑预览，再进入透视。");
        if(displayed!=session.Doc.View.Key)throw new InvalidOperationException("画面已更新，请重新进入透视。");
        MountRoad();
    }
    void MountRoad(){
        var data=new PerspectiveData(session);
        if(Rolling)AdvanceRoad();
        double at=canvas.PlaybackTick??data.Original;
        keys.Cancel();CloseQuick();session.Router.Context(EditMode.Perspective);
        road.Data=data;
        entryTick=road.Tick=at;
        canvas.InMotion=false;overview.PlaybackEnd=null;

        BeginRoadSession();
        road.Focus();RefreshRoad();
        if(!dividerReported&&divider.Notice.Length!=0){dividerReported=true;TransportWarning(divider.Notice);}
    }
    void KeepPosition(){
        if(road.Data?.Frame.Key.Document!=session.Doc.View.Key.Document)return;
        session.Origin=Math.Clamp(road.Tick,0,DeskMotion.Limit-session.Range);
    }
    void EscapeRoad(){
        if(batchArmed81!=null){batchArmed81=null;RefreshRoad();return;}
        if(road.RangeTickR7!=null){road.RangeTickR7=null;RefreshRoad();return;}
        if(coords110!=null){CloseCoord110(true);return;}
        if(fillStart108!=null){ClearFill108();return;}
        if(skyMenu109!=null||widthMenu110!=null){if(roadGrab?.Tool==WidthDrag110)DropRoadGrab();else CloseArrowMenu();return;}
        if(Rolling){PauseRoad();return;}
        if(!CanEditRoad)return;
        if(sliceTick!=null){ClearSlice();RefreshRoad();road.Focus();return;}
        if(!road.BatchR7)StagedSelection([]);
        ResetPile();ChangeRoadTool("select");road.Focus();
    }
    void RefreshRoad(){
        if(road.Data is not {} data)return;
        var air=buttons["stage-air"];
        air.Background=road.Air?Mint:ButtonBlue;air.Foreground=road.Air?Ink:Text;
        air.Content=road.Air?"AIR 开":"AIR 关";
        RefreshRoadTools();RefreshTransport();
        RefreshBrushHover();road.InvalidateVisual();
    }
    double wheelDebt,wheelAt;
    int wheelParts;
    PerspectiveData? wheelView;
    void SyncOverview(PerspectiveData data){
        if(!overview.Dragging)overview.Follow(road.Tick,road.Range,MaxTick(data));
    }
    bool StartTimeline(){
        if(!ViewingRoad||closed||modal||!IsActive||RoadCaptured||session.Router.Captured||
            displayed!=session.Doc.View.Key||session.Viewing!=null||session.Router.Control.Pattern!=null||
            !session.Router.Control.Preview.IsEmpty)return false;
        // Freeze the frame the pointer hit. PauseRoad samples the wall clock
        // again and scrolls the moving ruler before Begin can map the click.
        // After a delayed frame that can skip most of a note's approach.
        if(Rolling){StopClock();hits.Reset();RefreshRoad();}
        CloseArrowMenu();ClearBrushHover();CloseQuick();keys.Cancel();road.Focus();
        return true;
    }
    void SeekRoad(double tick){
        LeaveFieldR5();
        if(roadGrab?.Tool!=WidthDrag110)CloseArrowMenu();
        if(!double.IsFinite(tick)||closed)return;
        if(sliceEdit!=null){ClearSlice();RefreshRoadTools();}
        StopClock();hits.Reset();
        if(!ViewingRoad)flatData=new PerspectiveData(session);
        var data=Now!;
        tick=Math.Clamp(tick,0,Math.Max(IdleEnd(),MaxTick(data)));
        if(!ViewingRoad&&tick>MaxTick(data)){
            session.Origin=Math.Clamp(tick-session.Range/3,0,DeskMotion.Limit-session.Range);
            flatData=new PerspectiveData(session);
        }
        if(!ViewingRoad)CloseQuick();
        TransportFrame(tick,true);
        if(sliceTick is long lockTime&&(lockTime<road.Plane.Start||lockTime>road.Plane.Far))ClearSlice();
        if(ViewingRoad)RefreshRoad();else RefreshTransport();FocusEditor();
    }
    void StopClock(){
        frameCycle813++;queued=secondRequest813=false;
        road.ResetComboMotion();
        if(playing)audio.Pause();
        playing=false;
        if(sliceTick is long locked&&(locked<road.Plane.Start||locked>road.Plane.Far))ClearSlice();
        if(ViewingRoad&&roadEditing)RefreshRoadContext();watchdog.Stop();canvas.InMotion=false;overview.PlaybackEnd=null;
    }
    void PauseRoad(){
        // A pause crossing a silent offset boundary must not open a device
        // or enqueue a chord just to immediately cancel it.
        try{
            if(Rolling&&Now is {} data&&IsActive&&!closed&&session.Doc.View.Key==data.Frame.Key){
                double elapsed=Stopwatch.GetElapsedTime(started).TotalSeconds*rates[speedIndex];
                double tick=Math.Clamp(data.Timing.Tick(onPlay+elapsed),0,MaxTick(data));
                TransportFrame(tick,true);
                hits.Reset();
            }
        }finally{StopClock();}
        if(ViewingRoad)RefreshRoad();else{RefreshTransport();canvas.InvalidateVisual();overview.InvalidateVisual();}
    }
    void StartRoad(){
        if(editingNumber is {} field&&!ApplyNumber(field,true))return;
        LeaveFieldR5();
        if(!IsActive||closed||loadingSong||overview.Dragging||canvas.WheelEngaged||session.Router.Captured||
           session.Viewing!=null||session.Router.Control.Pattern!=null||patternBar?.IsVisible==true)return;
        CloseQuick();keys.Cancel();
        if(delayInput.IsKeyboardFocusWithin)ApplyDelay();
        if(!ViewingRoad&&!Rolling)flatData=new PerspectiveData(session);
        var data=Now!;
        var position=ViewingRoad?road.Tick:VisibleStart();
        if(position>=MaxTick(data))position=0;
        if(sliceEdit!=null)ClearSlice();
        if(roadGrab?.Tool!=WidthDrag110)CloseArrowMenu();
        ClearFill108();
        if(ViewingRoad&&!Rolling)road.PreparePlayback(position,rates[speedIndex]);
        RememberStart(data,position);
        onPlay=data.Timing.Seconds(position);
        BindFrames813(false);
        canvas.SetBrushPointer(null);ResizeCursor(false);playing=true;if(roadEditing){RefreshRoadContext();RefreshRoadTools();}
        if(!Rolling)return;
        road.ResetComboMotion();
        TransportFrame(position,true);
        if(!Rolling)return;
        long audioStart=SyncAudio(data,position,true);
        if(!Rolling)return;
        started=lastRefresh=lastRender=audioStart!=0?audioStart:Stopwatch.GetTimestamp();
        watchdog.Start();RequestFrame();RefreshTransport();
        HitFrame(data,position,true);
    }
    long SyncAudio(PerspectiveData data,double t,bool seek){
        if(!audio.Loaded)return 0;
        long first=audio.Sync(data.Timing.Seconds(t),rates[speedIndex],delay,Rolling,seek);
        if(audio.Error is {} message){
            StopClock();if(ViewingRoad)RefreshRoad();else RefreshTransport();TransportWarning(message);
        }
        return first;
    }
    void BindFrames813(bool retry){
        long current=++frameCycle813;
        queued=false;secondRequest813=retry;
        // Reuse this delegate until the play pass changes. A callback posted
        // before a focus loss, stop or rate change cannot steal a new frame.
        frameCallback=t=>{if(current==frameCycle813)FrameReady(t);};
    }
    void WatchFrame813(){
        if(!Rolling)return;
        long now=Stopwatch.GetTimestamp();
        bool overdue=queued&&Stopwatch.GetElapsedTime(lastRequested,now).TotalMilliseconds>=45;
        // Retry once per stall. If the compositor remains suspended, drive the
        // editor with the timer without accumulating unbounded pending frames.
        bool retry=overdue&&!secondRequest813;
        if(retry)BindFrames813(true);
        if(overdue||!queued||Stopwatch.GetElapsedTime(lastRender,now).TotalMilliseconds>=30)AdvanceRoad();
        if(retry)RequestFrame();
    }
    void RequestFrame(){
        if(closed||!Rolling||queued)return;
        queued=true;lastRequested=Stopwatch.GetTimestamp();
        try{RequestAnimationFrame(frameCallback);}
        catch(NotSupportedException){queued=false;}
    }
    void FrameReady(TimeSpan ignored){
        queued=secondRequest813=false;
        if(!Rolling||closed)return;
        if(Stopwatch.GetElapsedTime(lastRender).TotalMilliseconds>=2)AdvanceRoad();
        RequestFrame();
    }
    void TransportFrame(double tick,bool display){
        if(road.Data is {} chart){
            road.Tick=tick;
            // Use the same sample as the lane. Only the timestamp text and
            // global slider are throttled. A captured overview owns its map.
            if(Rolling)road.StepComboMotion(chart.Combo,tick,Stopwatch.GetTimestamp());
            else road.ResetComboMotion();
            SyncOverview(chart);
            if(!RoadCaptured)RefreshBrushHover();
            road.InvalidateVisual();
        }
        else FlatMark(tick,true);
        if(display)UpdateDisplay(Now,tick);
    }
    void AdvanceRoad(){
        if(!Rolling||Now is not {} data)return;
        if(!IsActive||closed||session.Doc.View.Key!=data.Frame.Key){
            StopClock();if(!closed)RefreshTransport();return;
        }
        try{
            long stamp=Stopwatch.GetTimestamp();
            bool late=Stopwatch.GetElapsedTime(lastRender,stamp).TotalMilliseconds>80;
            double rate=rates[speedIndex];
            double elapsed=Stopwatch.GetElapsedTime(started,stamp).TotalSeconds*rate;
            double end=MaxTick(data),tick=Math.Clamp(data.Timing.Tick(onPlay+elapsed),0,end);
            // Compare the audio position to a fresh sample before any redraw.
            // A positive offset may open the device partway through playback.
            long first=tick<end?SyncAudio(data,tick,false):0;
            if(!Rolling)return;
            if(first>stamp){started+=first-stamp;stamp=first;}
            lastRender=stamp;
            bool display=Stopwatch.GetElapsedTime(lastRefresh,stamp).TotalMilliseconds>=65||tick>=end;
            if(display)lastRefresh=stamp;
            TransportFrame(tick,display);
            if(late&&hits.Enabled)hits.DiscardBefore813(data,
                data.Timing.Tick(Math.Max(0,data.Timing.Seconds(tick)-.030*rate)));
            HitFrame(data,tick,false);
            if(tick>=end){StopClock();if(ViewingRoad)RefreshRoad();else RefreshTransport();}
        }catch(Exception e){StopClock();if(ViewingRoad)RefreshRoad();else RefreshTransport();TransportWarning(e.Message);}
    }
    bool TransportAction(string id){
        if(id is not ("flow-minus" or "flow-plus" or "hit-sound" or "stage-play" or "stage-speed"))return false;
        if(session.Router.Captured||session.Router.Control.Pattern!=null||patternBar?.IsVisible==true||session.Viewing!=null)return true;
        switch(id){
            case "hit-sound":
                bool requested=!hits.Enabled;
                hits.Toggle(audio,Now,PlayPosition,Rolling);
                if(requested&&!hits.Enabled)TransportWarning("按键音初始化失败，可点按钮重试。");
                PaintHitButton();break;
            case "stage-play":if(Rolling)PauseRoad();else StartRoad();break;
            case "stage-speed":
                if(Rolling)AdvanceRoad();
                speedIndex=(speedIndex+1)%rates.Length;
                if(Rolling)StartRoad();else RefreshTransport();break;
            case "flow-minus":case "flow-plus":
                road.SpeedSteps=Math.Clamp(road.SpeedSteps+(id=="flow-plus"?1:-1),1,60);
                if(sliceTick is long locked&&locked>road.Plane.Far)ClearSlice();
                RefreshRoad();break;
        }
        FocusEditor();return true;
    }
    void RoadAction(string id){
        if(road.Data is not {} data)return;
        if(id.StartsWith("pen-",StringComparison.Ordinal)){RoadCommand(id.Substring(4));return;}
        switch(id){
            case "density-less":case "density-more":StepDensity(id=="density-more");return;
            case "stage-grid":ChangeRoadTool("grid");break;
            case "stage-prev":SeekRoad(data.Next(road.Tick,false));break;
            case "stage-next":SeekRoad(data.Next(road.Tick,true));break;
            case "stage-home":SeekRoad(0);break;
            case "stage-return":SeekRoad(entryTick);break;
            case "stage-air":
                batchArmed81=null;
                CloseArrowMenu();road.Air=!road.Air;
                if(!road.Air){
                    if(sliceTick!=null)ClearSlice();
                    if(!HiddenNoteR5)road.MarkedAction=null;
                    if(IsSky(roadTool)){EndPath();roadTool="select";}
                    foreach(var path in book.Current)if(path.Sky&&path.Id!=coords110?.Path?.Id)road.UnmarkR5(path.Id);
                    if(road.Marked.Count==0&&road.ActionsR7.Count==0&&StageRouter.Control.Selection.Length==0)road.BatchR7=false;
                }
                ResetPile();RefreshRoad();break;
        }
        road.Focus();
    }
    string? HistoryAction110(Chord chord){
        var bindings=session.Router.Keys;
        if(bindings["history.undo"]==chord)return "undo";
        if(bindings["history.redo"]==chord||chord==new Chord("Z",Ctrl:true,Shift:true)&&
           bindings["history.redo"]==new Chord("Y",Ctrl:true)&&!bindings.Values.Contains(chord))return "redo";
        return null;
    }
    void RoadKey(KeyEventArgs e){
        if(road.Data is not {} data||!IsActive||keys.Composing||e.Source!=road||delayInput.IsKeyboardFocusWithin||dividerPicker.IsKeyboardFocusWithin||dividerPicker.IsDropDownOpen)return;
        if(e.KeyModifiers.HasFlag(KeyModifiers.Alt)&&e.Key==Key.F4)return;
        e.Handled=true;
        if(roadEditing&&!Rolling){
            if(e.Key==Key.Tab&&e.KeyModifiers==KeyModifiers.None&&LockAirBar110())return;
            string? action=null;
            if(DeskKeys.TryChord(e,out var chord)){
                var bindings=session.Router.Keys;
                if(bindings["selection.delete"]==chord)action="delete";
                else if(bindings["selection.copy"]==chord)action="copy-batch81";
                else if(bindings["selection.mirror"]==chord)action="mirror";
                else if(chord==new Chord("X",Ctrl:true))action="cut-batch81";
                else if(HistoryAction110(chord) is {} history)action=history;
                else if(chord==new Chord("S",Ctrl:true))action="save";
                else if(DeskKeys.IsHost(e)){
                    if(!keys.TakeRepeat()&&heldRoadCommands.Add(e.Key))
                        InvokeAction("export");
                    return;
                }
            }
            if(action!=null){
                if(!keys.TakeRepeat()&&heldRoadCommands.Add(e.Key))RoadCommand(action);
                return;
            }
            if(e.Key==Key.A&&e.KeyModifiers==KeyModifiers.Control&&roadTool=="select"){
                if(!keys.TakeRepeat()&&heldRoadCommands.Add(e.Key))RoadCommand("select-all81");
                return;
            }
            if(e.Key==Key.J&&e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift&&roadTool=="select"){
                if(!keys.TakeRepeat()&&heldRoadCommands.Add(e.Key))
                    RoadCommand(e.KeyModifiers==KeyModifiers.Shift?"join-guide81":"join-step81");
                return;
            }
        }
        if(e.KeyModifiers!=KeyModifiers.None)return;
        switch(e.Key){
            case Key.Enter:if(CanEditRoad&&(trail!=null||sliceTick!=null)){EndPath();RefreshRoad();}break;
            case Key.Escape:EscapeRoad();break;
            case Key.Home:SeekRoad(0);break;
            case Key.End:SeekRoad(data.Last);break;
            case Key.Left:case Key.Down:SeekRoad(PerspectiveData.GridStep(data.Time,road.Tick,-1,1,MaxTick(data)));break;
            case Key.Right:case Key.Up:SeekRoad(PerspectiveData.GridStep(data.Time,road.Tick,1,1,MaxTick(data)));break;
            case Key.PageUp:RoadAction("stage-next");break;
            case Key.PageDown:RoadAction("stage-prev");break;
        }
    }
}
