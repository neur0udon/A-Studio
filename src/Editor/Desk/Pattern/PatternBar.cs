using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AStudio;

internal sealed partial class DesktopWindow {
    Border? patternBar;
    readonly TextBlock quantity=Label("",13,Mint),spacing=Label("",13,Mint),drift=Label("",13,Mint),
        previewStatus=Label("",12,Soft);
    RepeatSpec patternSpec=new(3,1,0,4);
    RepeatSpec copyDefaults=new(3,1,0,4);
    StackPanel repeatControls=null!,alignControls=null!,transferControls=null!;
    ChartPoint placementPoint;
    bool basicPlacement;
    bool canRelocate;
    Phrase? activeClip;
    readonly TextBlock positionLabel=Label("",12,Mint);
    RepeatDraft? shownPattern;
    RepeatDraft? viewingEnd;
    Controller? owner;
    RevisionKey patternRevision;
    ImmutableArray<int> source;
    Control CreatePatternBar(){
        var bar=Row(8);
        var row=repeatControls=Row(5);
        bar.Children.Add(row);
        Button Add(string id,string caption,string tooltip){
            var b=Make("pattern-"+id,caption,tooltip);
            b.Padding=new Thickness(7,1);b.Height=28;
            row.Children.Add(b);return b;
        }
        void Spin(string key,string title,TextBlock value,int width){
            row.Children.Add(Label(title,12,Soft));
            Add(key+"-","−","减少"+title);
            value.Width=width;value.TextAlignment=Avalonia.Media.TextAlignment.Center;
            row.Children.Add(value);Add(key+"+","＋","增加"+title);
        }
        row.Children.Add(Label("节拍重复",14,Mint));
        row.Children.Add(Rule());Spin("copies","副本",quantity,24);
        Spin("gap","间隔",spacing,55);
        Spin("lane","每份移轨",drift,28);
        row.Children.Add(Rule());
        Add("beat","一拍","间隔设为一拍。自由模式使用 tick，可切回网格后再设一拍。");
        Add("same","同拍","在同一时间横向复制，自动取选区的横向跨度");
        row=alignControls=Row(5);
        bar.Children.Add(row);
        row.Children.Add(Label("网格对齐",14,Mint));
        Add("each","逐拍","同一个 tick 的所有键一起靠近最近格线");
        Add("group","整组","按最早一拍移动整个选区，保留所有时间间隔");
        row.Children.Add(Rule());row.Children.Add(Label("力度",12,Soft));
        foreach(var value in new[]{25,50,75,100})Add("q"+value,value+"%","向目标格线移动原间距的 "+value+"%");
        row=transferControls=Row(5);
        bar.Children.Add(row);
        row.Children.Add(Label("片段",14,Mint));
        Add("original","原位","使用暂存时的时间和轨道");
        Add("pin","用锚点","在谱面用 Alt + 右键指定新的起点，取最早 tick 和最左轨作为片段原点");
        row.Children.Add(positionLabel);
        row.Children.Add(Rule());
        Add("retain","保留方向","目标中已有同方向、同宽的可编辑键时可沿用方向");
        Add("basic","基础 A/U","所有 FLICK 转 A、ExTAP 转 U。位置、宽度及 TAP、AIR UC、DAMAGE 保持不变，放置后可再改向");
        Add("forget","清空暂存","只清除本窗口的片段，不影响谱面与普通复制");
        SpaceToolbar(bar);
        // Only the parameters can scroll. A shorter target must never move
        // Cancel onto the point where Apply was displayed a moment earlier.
        moveTarget.TextTrimming=Avalonia.Media.TextTrimming.None;
        bar.Children.Add(moveTarget);
        bar.Children.Add(directionCaption);
        var parameters=new ScrollViewer {
            Name="patternParameters",Content=bar,ClipToBounds=true,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };
        var commandRow=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto"),ColumnSpacing=8};
        commandRow.Children.Add(parameters);
        row=Row(8);
        row.Name="patternActions";
        row.VerticalAlignment=VerticalAlignment.Top;
        row.Children.Add(Rule());
        Add("locate","看末端","切换查看预览末端与起点，保留锚点和预览，不提交").Width=68;
        Add("apply","应用","一次提交全部改动，点击右栏「撤销」可整体撤销").Width=60;
        Add("cancel","取消","丢弃预览，保留选区与剪贴板").Width=60;
        Grid.SetColumn(row,1);
        commandRow.Children.Add(row);
        var help=new DockPanel();
        var nearest=Make("pattern-nearest","找空轨","保持时间和形状，预览最近的可用起轨。等距优先左侧，点应用才写入");
        nearest.Padding=new Thickness(9,1);nearest.Height=26;
        nearest.Margin=new Thickness(0,0,10,0);
        DockPanel.SetDock(nearest,Dock.Left);
        help.Children.Add(nearest);help.Children.Add(previewStatus);
        // Full status remains available through the existing tooltip and
        // the accessible name even when its single visible line is trimmed.
        previewStatus.PropertyChanged+=(_,e)=>{
            if(e.Property==TextBlock.TextProperty)
                Avalonia.Automation.AutomationProperties.SetName(previewStatus,previewStatus.Text??"");
        };
        var content=new StackPanel{Spacing=4,Children={commandRow,help}};
        patternBar=Band(content,12,6);patternBar.IsVisible=false;
        return patternBar;
    }
    void ClosePattern(){
        owner?.DiscardPattern();owner=null;shownPattern=null;viewingEnd=null;activeClip=null;
        if(patternBar!=null)patternBar.IsVisible=false;
    }
    bool MatchingPattern(){
        var ui=session.Router.Control;
        return owner==ui&&session.Doc.View.Key==patternRevision&&ui.Selection==source&&
               !session.Router.Captured&&ui.Preview.IsEmpty&&patternSpec.Divisions==session.Divisions&&
               ReferenceEquals(ui.Pattern,shownPattern)&&
            (patternSpec.Destination==null||patternSpec.Destination==session.Pin||(WaitingForPoint&&shownPattern==null))&&
               (patternSpec.Mode!=TimingMode.Transfer||activeClip!=null&&ReferenceEquals(session.Clip,activeClip));
    }
    void SyncPattern(){
        if(patternBar?.IsVisible!=true)return;
        if(!MatchingPattern()){ClosePattern();return;}
        var s=patternSpec;
        SyncSpacing(s);
        moveTarget.IsVisible=s.Destination!=null;
        repeatControls.IsVisible=s.Destination==null&&s.Horizontal==null&&s.Mode==TimingMode.Copies;
        transferControls.IsVisible=s.Mode==TimingMode.Transfer&&!s.RestoreDirections;
        directionCaption.IsVisible=s.RestoreDirections;
        buttons["pattern-apply"].Content=s.RestoreDirections?"改向":"应用";
        buttons["pattern-nearest"].IsVisible=transferControls.IsVisible;
        buttons["pattern-nearest"].IsEnabled=transferControls.IsVisible&&canRelocate&&shownPattern==null;
        alignControls.IsVisible=!s.RestoreDirections&&!moveTarget.IsVisible&&!spacingControls.IsVisible&&!repeatControls.IsVisible&&!transferControls.IsVisible;
        void Highlight(string name,bool on){
            var button=buttons["pattern-"+name];
            button.Background=on?Mint:ButtonBlue;button.Foreground=on?Ink:Text;
        }
        Highlight("each",s.Mode==TimingMode.ByTick);Highlight("group",s.Mode==TimingMode.WholeGroup);
        Highlight("retain",!basicPlacement);Highlight("basic",basicPlacement);
        buttons["pattern-pin"].IsEnabled=session.Pin!=null;
        foreach(string id in new[]{"pattern-original","pattern-retain","pattern-basic"})
            buttons[id].IsEnabled=!WaitingForPoint;
        positionLabel.Text=WaitingForPoint?"等待新目标":$"{placementPoint.Tick} · X {placementPoint.Lane:D2}";
        foreach(int value in new[]{25,50,75,100})Highlight("q"+value,value==s.Percent);
        quantity.Text=s.Copies.ToString();
        spacing.Text=s.Divisions==0?s.Gap+" tick":s.Gap==s.Divisions?"一拍":s.Gap+" 格";
        drift.Text=s.Lanes>0?"+"+s.Lanes:s.Lanes.ToString();
        buttons["pattern-apply"].IsEnabled=buttons["pattern-locate"].IsEnabled=shownPattern!=null;
        buttons["pattern-locate"].Content=shownPattern!=null&&ReferenceEquals(viewingEnd,shownPattern)?"看起点":"看末端";
        if(s.RestoreDirections&&shownPattern!=null)SyncDirectionCaption(shownPattern);
        buttons["pattern-apply"].Background=buttons["pattern-apply"].IsEnabled?Mint:ButtonBlue;
        buttons["pattern-apply"].Foreground=buttons["pattern-apply"].IsEnabled?Ink:Soft;
        buttons["pattern-beat"].IsEnabled=s.Divisions>0;
        buttons["pattern-copies-"].IsEnabled=s.Copies>1;
        buttons["pattern-copies+"].IsEnabled=s.Copies<64;
        buttons["pattern-lane-"].IsEnabled=s.Lanes> -15;
        buttons["pattern-lane+"].IsEnabled=s.Lanes<15;
        buttons["pattern-gap-"].IsEnabled=s.Gap>0;
        buttons["pattern-gap+"].IsEnabled=s.Gap<GridDensity.EveryTick;
    }
    void RepositionClip(ChartPoint point){
        if(patternBar?.IsVisible!=true)return;
        if(patternSpec.Destination!=null){PreviewMove(point);return;}
        if(patternSpec.Mode!=TimingMode.Transfer||patternSpec.RestoreDirections)return;
        shownPattern=null;
        if(!MatchingPattern()){ClosePattern();return;}
        placementPoint=point;
        PreviewClip();
    }
    void PreviewClip(bool nearest=false){
        shownPattern=null;canRelocate=false;
        try{
            int prior=placementPoint.Lane;
            var plan=shownPattern=nearest?session.NearestClip(patternRevision,placementPoint,basicPlacement):
                session.PreviewClip(patternRevision,placementPoint,basicPlacement);
            placementPoint=plan.Placement!.Anchor;
            var clip=plan.Placement!.Snapshot;
            int converted=plan.Rows.Where((n,i)=>n.After!.Kind!=clip.Notes[i].Kind).Count();
            previewStatus.Foreground=converted>0?Amber:Mint;
            string msg=converted>0?$" · {converted} 枚先用基础方向，放置后可单独还原":"";
            if(nearest)msg+=$" · 起轨 X {prior:D2} → X {placementPoint.Lane:D2}";
            previewStatus.Text=$"{clip.Track} r{clip.Revision} → {session.Track}　{plan.Rows.Length} 枚 · tick {plan.First} 至 {plan.Last}"+msg+" · Alt + 右键换位置，应用后才写入";
        }catch(ChartEditException e){
            canRelocate=!nearest&&DeskSession.CanRelocate(activeClip,placementPoint,e.Code);
            previewStatus.Foreground=Amber;previewStatus.Text=e.Message+
                (canRelocate?"　·　点「找空轨」可试移整段":"　·　Alt + 右键可以重新指定位置");
        }catch{ClosePattern();throw;}
        ToolTip.SetTip(previewStatus,previewStatus.Text);Redraw();
    }
    void PatternAction(string id){
        var ui=session.Router.Control;
        if((session.EnteringPoint&&id is "pattern-move" or "pattern-stamp")||
           WaitingForPoint&&id is not ("pattern-cancel" or "pattern-forget" or "pattern" or "pattern-align" or "pattern-space" or "pattern-freeze" or "pattern-directions"))
            throw new ChartEditException("ORIGIN",EntryHelp);
        if(id=="pattern-move"){StartMove(ui);return;}
        if(id=="pattern-directions"){OpenDirections(ui);return;}
        if(id=="pattern-freeze"){
            var clip=session.FreezeSelection(displayed);
            ClosePattern();canvas.Focus();
            session.Notify($"已暂存 {clip.Notes.Length} 枚 · 可切换谱面，Alt + 右键定起点，点「放置片段…」。关闭窗口后暂存清空。");return;
        }
        if(id=="pattern-cancel"){ClosePattern();canvas.Focus();session.Notify("已取消预览，原选区未改变");return;}
        if(id is "pattern" or "pattern-align" or "pattern-stamp" or "pattern-space"){
            bool transfer=id=="pattern-stamp";
            if(session.Router.Captured||!ui.Preview.IsEmpty||!transfer&&ui.Selection.IsEmpty||displayed!=session.Doc.View.Key)
                throw new InvalidOperationException("请先选中短键并结束拖动");
            if(transfer&&session.Clip==null)throw new InvalidOperationException("请先暂存片段");
            if(id=="pattern-align"&&session.Divisions==0)
                throw new InvalidOperationException("自由模式没有格线，请先选择每拍分度");
            ClosePattern();
            owner=ui;source=ui.Selection;patternRevision=displayed;
            patternSpec=id=="pattern-space"?new RepeatSpec(1,0,0,session.Divisions){Horizontal=SpacingStyle.Full}:
                id=="pattern"?copyDefaults with{Divisions=session.Divisions}:
                new(1,0,0,session.Divisions,transfer?TimingMode.Transfer:TimingMode.ByTick);
            if(transfer){
                activeClip=session.Clip!;
                basicPlacement=false;placementPoint=session.Pin??activeClip.Home;
            }
            patternBar!.IsVisible=true;
        }else if(patternBar?.IsVisible!=true||!MatchingPattern()){
            ClosePattern();throw new InvalidOperationException("选区或修订已改变，请重新预览");
        }
        canvas.Focus();
        if(id=="pattern-apply"&&shownPattern!=null){
            var selected=shownPattern;
            if(selected.Spec.RestoreDirections&&VisibleTurns(selected)==0)
                throw new ChartEditException("PREVIEW","改向目标全部在屏外，请先点「看目标」再确认");
            try{
                if(selected.Placement!=null)session.ApplyClip(selected);
                else ui.ConfirmPattern(selected);
            }
            finally{ClosePattern();}
            if(selected.Spec.RestoreDirections){
                session.Notify($"已还原 {selected.Rows.Length} 枚的片段方向。撤销一次回到基础方向，再撤销一次回到放置前。");
                return;
            }
            if(selected.Placement is {} p){
                if(session.DirectionCount>0){
                    session.Notify($"已放置 {selected.Rows.Length} 枚。点右栏「还原片段方向…」预览 {session.DirectionCount} 枚改向，继续编辑、切谱或重开将结束本次关联。");
                    return;
                }
                session.Notify($"已从 {p.Snapshot.Track} 放置 {selected.Rows.Length} 枚到 {session.Track}。点「撤销」可整组撤销。");return;
            }
            if(selected.Spec.Destination is {} dest){
                session.Notify($"已移动 {selected.Rows.Length} 枚到 tick {dest.Tick} · X {dest.Lane:D2}，可整组撤销。");return;
            }
            if(selected.Spec.Horizontal!=null){
                session.Notify($"同拍排布完成 · 横移 {selected.Rows.Length} 枚，点「撤销」可整组恢复。");return;
            }
            session.Notify(selected.Spec.Mode==TimingMode.Copies?
                $"已放置 {selected.Spec.Copies} 份 · 共 {selected.Rows.Length} 枚。点「撤销」可整组撤销":
                $"已调整 {selected.Rows.Length} 枚的时间，点「撤销」可整组撤销");
            return;
        }
        if(id=="pattern-locate"&&shownPattern!=null){
            bool end=!ReferenceEquals(viewingEnd,shownPattern);
            session.InspectDraft(shownPattern,end);
            viewingEnd=end?shownPattern:null;
            Redraw();return;
        }
        var s=patternSpec;
        if(s.RestoreDirections)throw new ChartEditException("PREVIEW","请确认改向或取消预览");
        if(s.Destination!=null)throw new ChartEditException("PREVIEW","请重新指定移动目标，或取消预览");
        if(s.Horizontal!=null){SpaceAction(ui,s,id);return;}
        if(s.Mode==TimingMode.Transfer){
            switch(id){
                case "pattern-stamp":break;
                case "pattern-nearest":
                    if(canRelocate&&shownPattern==null)PreviewClip(true);
                    return;
                case "pattern-basic":basicPlacement=true;break;
                case "pattern-retain":basicPlacement=false;break;
                case "pattern-original":placementPoint=activeClip!.Home;break;
                case "pattern-pin":placementPoint=session.Pin??throw new InvalidOperationException("请先用 Alt + 右键指定锚点");break;
                case "pattern-forget":
                    ClosePattern();session.ForgetClip();session.Notify("暂存片段已清空，谱面未改变");return;
                default:throw new InvalidOperationException("请重新预览片段");
            }
            PreviewClip();return;
        }
        if(id=="pattern-same"){
            var items=source.Select(i=>session.Doc.View.Items[i]).ToArray();
            int left=items.Min(i=>i.X),right=items.Max(i=>i.X+i.Width);
            int span=right-left;
            int direction=16-right>=left?1:-1;
            s=s with{Lanes=direction*Math.Min(span,15),Gap=0,
                Copies=Math.Max(1,Math.Min(s.Copies,Math.Max(16-right,left)/span))};
        }else s=id switch{
            "pattern-copies-"=>s with{Copies=s.Copies-1},"pattern-copies+"=>s with{Copies=s.Copies+1},
            "pattern-gap-"=>s with{Gap=s.Gap-1},"pattern-gap+"=>s with{Gap=s.Gap+1},
            "pattern-lane-"=>s with{Lanes=s.Lanes-1},"pattern-lane+"=>s with{Lanes=s.Lanes+1},
            "pattern-beat"=>s with{Gap=s.Divisions,Lanes=0},
            "pattern-each"=>s with{Mode=TimingMode.ByTick},"pattern-group"=>s with{Mode=TimingMode.WholeGroup},
            "pattern-q25"=>s with{Percent=25},"pattern-q50"=>s with{Percent=50},
            "pattern-q75"=>s with{Percent=75},"pattern-q100"=>s with{Percent=100},
            "pattern" or "pattern-align"=>s,_=>throw new InvalidOperationException("请重新预览")
        };
        patternSpec=s;shownPattern=null;
        try{
            var result=shownPattern=ui.PlanPattern(patternRevision,s);
            previewStatus.Foreground=Mint;
            if(s.Mode==TimingMode.Copies)copyDefaults=s;
            string info=s.Mode==TimingMode.Copies?(s.Gap==0?"同拍横向复制":s.Divisions==0?"自由间隔":GridDensity.Display(s.Divisions)):
                $"{GridDensity.Display(s.Divisions)}  ·  {s.Percent}%  ·  最大移动 {result.Rows.Max(v=>Math.Abs(v.After!.Tick-v.Before!.Tick))} tick";
            previewStatus.Text=$"预览 {result.Rows.Length} 枚  ·  tick {result.First} 到 {result.Last}  ·  "+info+"  ·  尚未提交，Esc 取消";
        }catch(ChartEditException ex){
            previewStatus.Foreground=Amber;previewStatus.Text="无法放置  ·  "+ex.Message;
        }catch{ClosePattern();throw;}
        ToolTip.SetTip(previewStatus,previewStatus.Text);Redraw();
    }
}
