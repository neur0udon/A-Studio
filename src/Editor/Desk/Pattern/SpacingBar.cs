using Avalonia.Controls;
using Avalonia.Media;
namespace AStudio;

internal sealed partial class DesktopWindow
{
    StackPanel spacingControls=null!;
    readonly TextBlock laneGap=Label("",13,Mint);
    static readonly (string Id,SpacingStyle Style,string Tip)[] spacingOptions=[
        ("space-left",SpacingStyle.Left,"各组选中短键在最左轨开始，按指定间隙排列"),
        ("space-center",SpacingStyle.Center,"各组在十六轨中居中，无法平分时左边少留一轨"),
        ("space-right",SpacingStyle.Right,"各组在最右轨结束，按指定间隙排列"),
        ("space-full",SpacingStyle.Full,"首尾贴合十六轨两端，平均分配剩余空轨"),
        ("space-span",SpacingStyle.Span,"保持最左和最右键的位置，均匀分配中间的空轨")
    ];
    void SpaceToolbar(StackPanel bar)
    {
        var group=spacingControls=Row(5);
        bar.Children.Add(group);
        group.Children.Add(Label("同拍排布",14,Mint));group.Children.Add(Rule());
        void Add(string key,string name,string tip){
            var button=Make("pattern-"+key,name,tip);
            button.Padding=new Avalonia.Thickness(8,1);button.Height=28;
            group.Children.Add(button);
        }
        foreach(var op in spacingOptions)Add(op.Id,ChordSpacing.Label(op.Style),op.Tip);
        group.Children.Add(Rule());group.Children.Add(Label("间隙",12,Soft));
        Add("space-minus","−","各组相邻键之间少留一轨");
        laneGap.Width=42;laneGap.TextAlignment=TextAlignment.Center;
        group.Children.Add(laneGap);
        Add("space-plus","＋","各组相邻键之间多留一轨");
    }
    void SyncSpacing(RepeatSpec s)
    {
        spacingControls.IsVisible=s.Horizontal.HasValue;
        if(s.Horizontal is not {} style)return;
        foreach(var option in spacingOptions){
            var b=buttons["pattern-"+option.Id];
            b.Foreground=option.Style==style?Ink:Text;
            b.Background=option.Style==style?Mint:ButtonBlue;
        }
        bool compact=ChordSpacing.Compact(style);
        laneGap.Text=compact?s.Gap+" 轨":"自动";
        buttons["pattern-space-minus"].IsEnabled=compact&&s.Gap>0;
        buttons["pattern-space-plus"].IsEnabled=compact&&s.Gap<14;
    }
    void SpaceAction(Controller ui,RepeatSpec s,string id)
    {
        var next=s;
        if(id is "pattern-space-plus" or "pattern-space-minus"){
            if(!ChordSpacing.Compact(s.Horizontal!.Value))return;
            next=s with{Gap=Math.Clamp(s.Gap+(id=="pattern-space-plus"?1:-1),0,14)};
        }else if(id!="pattern-space"){
            int index=Array.FindIndex(spacingOptions,v=>id=="pattern-"+v.Id);
            if(index<0)return;
            next=s with{Horizontal=spacingOptions[index].Style};
        }
        patternSpec=next;
        shownPattern=null;viewingEnd=null;
        try{
            var result=shownPattern=ui.PlanPattern(patternRevision,next);
            int beats=result.Rows.Select(c=>c.After!.Tick).Distinct().Count();
            previewStatus.Foreground=Mint;
            previewStatus.Text=$"{ChordSpacing.Label(next.Horizontal!.Value)}  ·  {beats} 个时刻，移动 {result.Rows.Length} 枚  ·  只改起轨，单键保持原位  ·  应用后可整组撤销";
        }catch(ChartEditException e){
            previewStatus.Foreground=Amber;
            previewStatus.Text="未移动  ·  "+e.Message;
        }catch{ClosePattern();throw;}
        ToolTip.SetTip(previewStatus,previewStatus.Text);Redraw();
    }
}
