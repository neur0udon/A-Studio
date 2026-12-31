using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow {
    readonly Border timingPanel81=new(){
        Name="timingPanel81",IsVisible=false,Width=374,MaxHeight=450,ClipToBounds=true,
        Background=Brush("#101F2E"),BorderBrush=Brush("#4B6983"),BorderThickness=new Thickness(1),
        CornerRadius=new CornerRadius(9),Padding=new Thickness(14,12),Margin=new Thickness(14,12,14,10),
        HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,ZIndex=15
    };
    readonly Button timingButton81=PanelKey108("BPM"),timingApply81=PanelKey108("应用",true),
        timingCancel81=PanelKey108("取消"),timingClose81=PanelKey108("×");
    readonly TextBox baseBpm813=AxisEntry108("基准 BPM，音乐与判定使用的固定速度","正数");
    readonly TextBlock legacyTiming813=Label("旧谱按变速判定。应用修改后将固定基准并替换主轴滚速。",12,Amber);
    readonly StackPanel timingRows81=new(){Name="timingRows81",Spacing=6,Margin=new Thickness(0,0,9,0)};
    readonly TextBlock timingError81=Label("",12,Amber);
    readonly ScrollViewer timingScroll81=new(){
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto
    };
    readonly List<(string Text,bool Origin)> timingDraft81=[];
    TempoText81? timingOriginal81;
    Guid timingDocument813;
    bool TimingEditing81=>timingPanel81.IsVisible;

    Control TimingButton81(){
        var face=Row(4);
        face.Children.Add(new PathIcon{Width=16,Height=16,Foreground=Mint,Data=Geometry.Parse(
            "M2,21 L7,2 H14 L15.5,7.7 L13.9,9.4 L12.5,4 H8.5 L4.6,19 H16.4 L15,13.9 L16.6,12.2 L19,21 Z "+
            "M8.2,16.4 L17.8,5.1 L16.6,4.1 L19.7,0.5 L23.4,3.6 L20.4,7.2 L19.3,6.3 L9.7,17.6 Z")});
        face.Children.Add(Label("BPM",13));
        timingButton81.Name=nameof(timingButton81);
        timingButton81.Content=face;timingButton81.Focusable=false;
        timingButton81.Height=28;timingButton81.Padding=new Thickness(6,1);
        AutomationProperties.SetName(timingButton81,"BPM 与拍号");
        ToolTip.SetTip(timingButton81,"编辑 BPM 与拍号，再次点击取消编辑");
        timingButton81.Click+=(_,_)=>{if(TimingEditing81)CloseTiming81();else OpenTiming81();};
        return timingButton81;
    }

    void AddTimingPanel81(Grid view){
        var body=new Grid{RowDefinitions=new("Auto,Auto,*,Auto,Auto")};
        void Place(Control c,int row){Grid.SetRow(c,row);body.Children.Add(c);}
        var title=Label("BPM 与拍号",16);
        title.FontWeight=FontWeight.SemiBold;
        timingClose81.Name=nameof(timingClose81);timingClose81.Width=27;timingClose81.Height=26;
        timingClose81.Margin=new Thickness(10,0,0,0);timingClose81.Padding=new Thickness(1);
        AutomationProperties.SetName(timingClose81,"关闭并放弃更改");
        Place(FillRow108("*,Auto,Auto",title,Label("480 t/四分音符",12,Mint),timingClose81),0);
        var help=new StackPanel{Spacing=3,Margin=new Thickness(0,7,0,9)};
        baseBpm813.Name=nameof(baseBpm813);
        baseBpm813.FontSize=14;baseBpm813.MinHeight=30;baseBpm813.Height=32;
        baseBpm813.Padding=new Thickness(6,2);baseBpm813.Margin=new Thickness(9,0,0,0);
        baseBpm813.PropertyChanged+=(_,e)=>{
            if(TimingEditing81&&e.Property==TextBox.TextProperty)ReadTiming81();
        };
        help.Children.Add(FillRow108("Auto,*",Label("基准 BPM",13,Mint),baseBpm813));
        legacyTiming813.Name=nameof(legacyTiming813);
        help.Children.Add(legacyTiming813);
        Place(help,1);
        timingScroll81.Content=timingRows81;Place(timingScroll81,2);
        timingError81.Name=nameof(timingError81);timingError81.Margin=new Thickness(0,7,0,0);
        timingError81.TextWrapping=TextWrapping.Wrap;timingError81.MaxLines=2;
        Place(timingError81,3);
        timingApply81.Name=nameof(timingApply81);timingCancel81.Name=nameof(timingCancel81);
        timingApply81.Width=74;timingCancel81.Width=64;timingApply81.Margin=new Thickness(7,0,0,0);
        var end=FillRow108("*,Auto,Auto",Label("＋ 在判定线处添加",12,Soft),timingCancel81,timingApply81);
        end.Margin=new Thickness(0,10,0,0);Place(end,4);
        timingPanel81.Child=body;
        Grid.SetRow(timingPanel81,3);view.Children.Add(timingPanel81);
        KeyboardNavigation.SetTabNavigation(timingPanel81,KeyboardNavigationMode.Cycle);
        timingPanel81.AddHandler(KeyDownEvent,(_,e)=>{
            if(e.Key==Key.Escape){e.Handled=true;CloseTiming81();}
        },RoutingStrategies.Tunnel);
        timingApply81.Click+=(_,_)=>CommitTiming81();
        timingCancel81.Click+=(_,_)=>CloseTiming81();
        timingClose81.Click+=(_,_)=>CloseTiming81();
        session.ChangedDocument+=CloseTiming81;
    }

    void OpenTiming81(){
        if(closed||modal||RoadCaptured||overview.Dragging||!ViewingRoad)return;
        try{
            if(Rolling)PauseRoad();
            LeaveFieldR5();
            if(!CanEditRoad)return;
            keys.Cancel();ClearBrushHover();CloseArrowMenu();
            var source=CurrentTiming81();
            timingDocument813=session.Doc.View.Key.Document;
            timingOriginal81=source with{Tempos=[..source.Tempos],Meters=[..source.Meters]};
            double first=source.Tempos[0].Bpm;
            legacyTiming813.IsVisible=source.BaseBpm813==null&&source.Tempos.Any(t=>t.Bpm!=first);
            // The header survives closing. Do not let field undo restore a discarded draft.
            baseBpm813.IsUndoEnabled=false;
            baseBpm813.Text=(source.BaseBpm813??first).ToString("R",CultureInfo.InvariantCulture);
            baseBpm813.IsUndoEnabled=true;
            timingDraft81.Clear();
            foreach(string line in source.PanelLines913())
                timingDraft81.Add((line,timingDraft81.Count==0||timingDraft81.Count==source.Tempos.Length));
            timingPanel81.IsVisible=true;
            timingButton81.Background=Brush("#27505B");
            RefillTiming81(0,0);
        }catch(Exception ex){
            CloseTiming81();RoadReport(ex.Message,true);
        }
    }
    void CloseTiming81(){
        if(!TimingEditing81)return;
        timingPanel81.IsVisible=false;timingButton81.Background=ButtonBlue;
        timingOriginal81=null;timingDraft81.Clear();timingRows81.Children.Clear();
        timingScroll81.Offset=default;
        if(!closed&&!modal)FocusEditor();
    }

    // Avalonia freezes Name after styling. Keep earlier fields (including their
    // undo stacks) and rebuild only the suffix whose row numbers have changed.
    void RefillTiming81(int start,int focus){
        var children=timingRows81.Children;
        while(children.Count>start)children.RemoveAt(children.Count-1);
        for(int i=start;i<timingDraft81.Count;i++){
            int index=i;
            var (text,origin)=timingDraft81[i];
            var input=AxisEntry108($"第 {i+1} 行，BPM 或拍号","");
            input.Name=$"timingLine81_{i}";input.Text=text;
            input.FontSize=14;input.MinHeight=30;input.Height=32;input.Padding=new Thickness(6,2);
            Button ActionKey(string name,string caption,string tip){
                var b=PanelKey108(caption);
                b.Name=$"{name}_{index}";b.Width=29;b.Height=30;b.FontSize=16;
                b.Padding=new Thickness(0);b.Margin=new Thickness(5,0,0,0);
                AutomationProperties.SetName(b,$"第 {index+1} 行，{tip}");
                ToolTip.SetTip(b,tip);return b;
            }
            var add=ActionKey("timingAdd81","＋","在判定线新增同类记录。位置已占用时，BPM 顺延一拍，拍号顺延一小节。");
            var remove=ActionKey("timingDelete81","×",origin?"起始速度和拍号可修改，不能删除":"删除这一行");
            remove.IsEnabled=!origin;add.Foreground=Mint;
            var row=FillRow108("*,Auto,Auto",input,add,remove);
            bool Live()=>TimingEditing81&&index<children.Count&&children[index]==row;
            input.PropertyChanged+=(_,e)=>{
                if(e.Property!=TextBox.TextProperty||!Live())return;
                timingDraft81[index]=(input.Text??"",origin);ReadTiming81();
            };
            add.Click+=(_,_)=>{if(Live())InsertTiming81(index);};
            remove.Click+=(_,_)=>{
                if(!Live()||origin)return;
                timingDraft81.RemoveAt(index);
                RefillTiming81(index,Math.Min(index,timingDraft81.Count-1));
            };
            children.Add(row);
        }
        ReadTiming81();
        var target=(TextBox)((Grid)children[focus]).Children[0];
        target.Focus();target.SelectAll();
        Avalonia.Threading.Dispatcher.UIThread.Post(()=>{
            if(TimingEditing81&&target.IsKeyboardFocusWithin)target.BringIntoView();
        });
    }

    void TimingError81(string message){
        timingError81.Text=message;timingError81.IsVisible=message.Length!=0;
        ToolTip.SetTip(timingError81,message.Length==0?null:message);
    }
    TempoText81? ReadTiming81(){
        try{
            int empty=timingDraft81.FindIndex(r=>string.IsNullOrWhiteSpace(r.Text));
            if(empty>=0)throw new InvalidDataException($"第 {empty+1} 行为空，请填写或删除这一行。");
            var value=TempoText81.ParsePanel913(timingDraft81.Select(r=>r.Text),baseBpm813.Text??"");
            TimingError81("");timingApply81.IsEnabled=true;
            return value;
        }catch(Exception ex){
            TimingError81(ex.Message);timingApply81.IsEnabled=false;return null;
        }
    }

    void InsertTiming81(int index){
        if(ReadTiming81() is not {} value)return;
        try{
            long tick=(long)Math.Round(PlayPosition,MidpointRounding.AwayFromZero);
            var clock=ChartClock81(value);
            string line;
            if(timingDraft81[index].Text.TrimStart().StartsWith("@BEAT",StringComparison.Ordinal)){
                var origins=MeterOrigins.For(clock);
                int bar=checked((int)DeskOverviewScale.BarAt110(origins,tick));
                foreach(var m in value.Meters)if(m.Bar==bar)bar++;
                var meter=value.Meters.Last(m=>m.Bar<=bar);
                long at=DeskOverviewScale.EdgeForBar110(origins,bar);
                if(at>DeskMotion.Limit)throw new InvalidOperationException("已到谱面末端，请选择更早的时间。");
                line=FormattableString.Invariant($"@BEAT {at} {meter.Top} {meter.Bottom}");
            }else{
                foreach(var t in value.Tempos)if(t.Tick==tick){
                    long next=(long)Math.Round(PerspectiveData.GridStep(clock,tick,1,1,DeskMotion.Limit),MidpointRounding.AwayFromZero);
                    if(next<=tick)throw new InvalidOperationException("已到谱面末端，请选择更早的时间。");
                    tick=next;
                }
                line=value.NewPanelBpm913(tick);
            }
            timingDraft81.Insert(index+1,(line,false));
            RefillTiming81(index+1,index+1);
        }catch(Exception ex){TimingError81(ex.Message);}
    }

    static bool SameTimingRows813(TempoText81 a,TempoText81 b)=>
        a.Tempos.SequenceEqual(b.Tempos)&&a.Meters.SequenceEqual(b.Meters);

    void CommitTiming81(){
        if(!TimingEditing81||closed||modal||timingOriginal81 is not {} original||ReadTiming81() is not {} value)return;
        try{
            if(Rolling)PauseRoad();
            LeaveFieldR5();
            if(!TimingEditing81||!ReferenceEquals(timingOriginal81,original))return;
            if(!CanEditRoad||RoadCaptured||overview.Dragging)
                throw new InvalidOperationException("请先结束当前操作，再应用 BPM 与拍号。");
            // A non-modal editor can survive navigation and chart undo/redo.
            // Never overwrite timing changes made since this draft was opened.
            var current=CurrentTiming81();
            if(session.Doc.View.Key.Document!=timingDocument813||current.BaseBpm813!=original.BaseBpm813||
               !SameTimingRows813(current,original))
                throw new InvalidOperationException("谱面、基准 BPM 或速度与拍号已更新，请关闭面板后重新编辑。");
            // An unchanged legacy chart must keep its variable judgement clock.
            if(value.BaseBpm813!=(original.BaseBpm813??original.Tempos[0].Bpm)||!SameTimingRows813(value,original))
                ApplyTiming81(value);
            CloseTiming81();
        }catch(Exception ex){TimingError81(ex.Message);}
    }
}
