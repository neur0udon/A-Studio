using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
namespace AStudio;

internal sealed partial class DesktopWindow
{
    Control reviewPanel=null!;
    InspectionMap? reviewMap;
    InspectionStep? reviewStep;
    InspectionFilter reviewFilter;
    readonly TextBlock reviewCount=Label("",12,Mint),reviewKind=Label("",15,Text),
        reviewPosition=Label("",13,Mint),reviewSource=Label("",11,Soft),
        reviewMetadata=Label("",12,Text),reviewNote=Label("",12,Soft);
    static readonly string[] filterNames=["所有记录","可编辑物件","受保护物件","时间事件","位置待核","同拍物件","实际重叠"];
    static string ReviewName(string kind)=>kind switch{
        "FlickAuto"=>"FLICK A","FlickLeft"=>"FLICK L","FlickRight"=>"FLICK R",
        "FlickNone" or "FlickNeutral"=>"FLICK N","Damage"=>"DAMAGE","Tap"=>"TAP","AirUC"=>"AIR UC",
        "ExUp"=>"ExTAP U","ExDown"=>"ExTAP D","ExLeft"=>"ExTAP L","ExRight"=>"ExTAP R",
        "ExCentre"=>"ExTAP C","ExRotateLeft"=>"ExTAP RL","ExRotateRight"=>"ExTAP RR","ExInOut"=>"ExTAP IO",
        "beat" or "BEAT"=>"拍号  BEAT","bpm " or "BPM"=>"速度  BPM",
        "til " or "TIL"=>"TIL","smod" or "SPDMOD"=>"SPDMOD",_=>kind.Trim()
    };
    Control ReviewPanel(){
        Button Btn(string name,string label,string tip){
            var b=Make("inspect-"+name,label,tip);
            b.HorizontalAlignment=HorizontalAlignment.Stretch;
            b.MinWidth=0;b.Padding=new Thickness(2,1);
            return b;
        }
        Grid Line(params Button[] items){
            var g=new Grid{ColumnDefinitions=new(string.Join(",4,",Enumerable.Repeat("*",items.Length)))};
            for(int i=0;i<items.Length;i++){Grid.SetColumn(items[i],2*i);g.Children.Add(items[i]);}
            return g;
        }
        var box=new Grid{RowDefinitions=new("Auto,Auto,Auto,*,Auto,Auto")};
        void Put(Control c,int n){Grid.SetRow(c,n);box.Children.Add(c);}
        var top=new DockPanel{Margin=new Thickness(0,0,0,8)};
        DockPanel.SetDock(reviewCount,Dock.Right);
        top.Children.Add(reviewCount);
        var heading=Label("谱面校对",15);heading.FontWeight=FontWeight.SemiBold;
        top.Children.Add(heading);Put(top,0);
        var cycle=Btn("filter","所有记录  ›","依次浏览全部、可编辑、受保护、事件、待核位置、同拍和实际重叠。");
        cycle.Margin=new Thickness(0,0,0,6);Put(cycle,1);
        Put(Line(Btn("first","首条","当前分类第一条"),Btn("prev","上条","浏览上一条，越过首条后从末尾继续"),
                 Btn("next","下条","浏览下一条，越过末尾后从首条继续"),Btn("last","末条","当前分类最后一条")),2);
        var summary=new StackPanel{Spacing=7,Margin=new Thickness(0,11,3,8)};
        foreach(var c in new[]{reviewKind,reviewPosition,reviewMetadata,reviewSource,reviewNote}){
            c.TextWrapping=TextWrapping.Wrap;c.TextTrimming=TextTrimming.None;
            summary.Children.Add(c);
        }
        reviewKind.FontWeight=FontWeight.SemiBold;
        Put(new ScrollViewer{Content=summary,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto},3);
        Put(Line(Btn("jump","定位","按记录的精确 tick 定位，保留原选区"),
            Btn("select","选中物件","跳到这一枚物件并单选。只读物件仍不可编辑。")),4);
        var follow=Btn("follow","跟随画布选区","在「所有记录」中找到画布上单选的物件，不改变视野。");
        follow.Margin=new Thickness(0,6,0,0);Put(follow,5);
        return new Border{Background=PanelBlue,BorderThickness=new Thickness(1,0,0,0),
            BorderBrush=Brush("#31485C"),Padding=new Thickness(12,12,12,11),Child=box,IsVisible=false};
    }
    void FirstReview(){
        var rows=reviewMap!.Rows(session.Doc,reviewFilter);
        reviewStep=rows.IsEmpty?null:new(rows[0],1,rows.Length,false);
    }
    bool CanReviewJump()=>!session.Router.Captured&&session.Router.Control.Preview.IsEmpty&&
        session.Router.Control.Pattern==null&&patternBar?.IsVisible!=true;
    void RefreshReview(){
        bool show=reviewPanel.IsVisible;
        inspector.IsVisible=showTools&&!show;
        var more=buttons["more-tools"];
        if(inspector.IsVisible){more.Background=Mint;more.Foreground=Ink;}
        more.Content=inspector.IsVisible?"收起工具":"工具与历史";
        foreach(string id in new[]{"undo","redo"}){
            var source=inspector.HistoryButton(id);
            buttons[id].IsEnabled=source.IsEnabled;
            buttons[id].Content=source.Content;
        }
        var toggle=buttons["inspect"];
        toggle.Content=show?"收起校对":"谱面校对";
        if(!show)return;
        toggle.Background=Mint;toggle.Foreground=Ink;
        if(reviewMap==null||!reviewMap.IsCurrent(session.Doc)){
            if(reviewMap?.Key.Document!=session.Doc.View.Key.Document)reviewFilter=InspectionFilter.All;
            reviewMap=InspectionMap.Capture(session.Doc);
            FirstReview();
        }
        var line=reviewStep?.Line;
        var filter=buttons["inspect-filter"];
        filter.Content=$"{(int)reviewFilter+1} / {filterNames.Length}    {filterNames[(int)reviewFilter]}    ›";
        filter.Background=Brush("#214657");
        reviewCount.Text=reviewStep is {} item?$"{item.Ordinal} / {item.Total}":"0 / 0";
        foreach(var op in new[]{"first","prev","next","last"})buttons["inspect-"+op].IsEnabled=line!=null;
        bool available=CanReviewJump();
        buttons["inspect-jump"].IsEnabled=available&&line?.CanJump==true;
        buttons["inspect-select"].IsEnabled=available&&line is {Event:false,CanJump:true};
        buttons["inspect-follow"].IsEnabled=session.Router.Control.Selection.Length==1;
        if(line==null){
            reviewKind.Text="此分类暂无记录";
            reviewPosition.Text=reviewSource.Text=reviewMetadata.Text="";
            reviewNote.Text="点击上方分类切换，或在画布单选一枚物件后点击「跟随画布选区」。";
            reviewNote.Foreground=Soft;
            return;
        }
        var kind=line.ExistingFlickN?"FLICK N":ReviewName(line.Kind);
        if(line.Protected&&!line.Event){
            string friendly=DeskPaint.ProtectedName(line.Kind);
            if(friendly!=line.Kind)kind=friendly;
        }
        reviewKind.Text=$"{kind}   ·   #{line.Index}";
        reviewPosition.Text=line.Tick is {} tick?$"tick {tick}":"位置待核  ·  无法定位";
        reviewPosition.Foreground=line.CanJump?Mint:Amber;
        reviewSource.Text=line.Location+(kind!=line.Kind.Trim()?$"   ·   {line.Kind.Trim()}":"");
        if(line.Event){
            string axis=line.Axis is {} a?$"    轴 {a}":"";
            string value=line.Kind is "BPM" or "bpm "?$"速度  {line.Value} BPM":$"数值  {line.Value}";
            reviewMetadata.Text=line.Unit=="tick"&&line.Tick==line.Raw?value:$"{line.Unit} {line.Raw}{axis}\n{value}";
        }else{
            string lane=line.Lane is {} x?$"X {x:D2}    宽 {line.Width}":"轨道位置待核";
            reviewMetadata.Text=lane+$"\n同拍另有 {line.SameTickPeers} 枚    重叠 {line.OverlapPeers} 枚";
        }
        bool layered=!line.Event&&!line.Protected&&line.OverlapPeers>0;
        string explanation=!available?"请先完成或取消当前手势或预览，再使用定位。":
            !string.IsNullOrEmpty(line.Reason)?line.Reason:
            layered?"地面与 AIR 在此处叠放。可单选当前音符独立编辑。":
            line.OverlapPeers>0?"存在相交区间，可定位检查。":"可编辑短键。浏览记录不会修改谱面。";
        reviewNote.Text=explanation;
        reviewNote.Foreground=!available||!line.CanJump||(line.OverlapPeers>0&&!layered)||(line.Protected&&!line.Event)?Amber:Soft;
    }
    void ReviewAction(string id){
        if(id=="inspect"){
            reviewPanel.IsVisible=!reviewPanel.IsVisible;
            canvas.Focus();Redraw();return;
        }
        if(!reviewPanel.IsVisible||reviewMap==null)return;
        if(!reviewMap.IsCurrent(session.Doc)){Redraw();return;}
        var doc=session.Doc;
        if(id=="inspect-filter"){
            reviewFilter=(InspectionFilter)(((int)reviewFilter+1)%filterNames.Length);
            FirstReview();
        }else if(id=="inspect-follow"){
            var selection=session.Router.Control.Selection;
            if(selection.Length!=1)return;
            var line=reviewMap.ObjectAt(doc,displayed,selection[0]);
            reviewFilter=InspectionFilter.All;
            reviewStep=reviewMap.Select(doc,reviewFilter,line.Address);
        }else if(reviewStep is {} selected){
            if(id is "inspect-select" or "inspect-jump"){
                if(!CanReviewJump())throw new ChartEditException("CAPTURE","请先完成或取消当前手势或预览");
                var line=reviewMap.Target(doc,selected.Line.Address);
                if(id=="inspect-select"){
                    if(line.Event)return;
                    session.Router.Control.SelectAt(reviewMap.Key,false,line.Index);
                }
                canvas.Focus();canvas.Jump(line.Tick!.Value);
                return;
            }
            var action=id switch{
                "inspect-prev"=>Traverse.Previous,"inspect-next"=>Traverse.Next,
                "inspect-first"=>Traverse.First,"inspect-last"=>Traverse.Last,
                _=>throw new InvalidOperationException("未知校对动作")
            };
            reviewStep=reviewMap.Step(doc,reviewFilter,action,selected.Line.Address);
        }
        canvas.Focus();
        if(checkpoint.StorageFault){Redraw();return;}
        if(reviewStep is {} current){
            string description=current.Line.CanJump?"可点「定位」查看原始时刻":"此项仅显示原始记录";
            session.Notify($"校对  ·  {filterNames[(int)reviewFilter]}  {current.Ordinal} / {current.Total}    {description}");
        }else session.Notify("此分类没有记录，点击分类名称可以切换。");
    }
}
