using Avalonia;
using Avalonia.Controls;
namespace AStudio;

internal sealed partial class DesktopWindow
{
    readonly TextBlock directionCaption=Label("",13,Mint);
    int VisibleTurns(RepeatDraft plan){
        int count=0;
        double min=session.Origin,max=min+session.Range;
        foreach(var row in plan.Rows)
            if(row.After is {} n&&n.Tick>=min&&n.Tick<=max)count++;
        return count;
    }
    void SyncDirectionCaption(RepeatDraft plan){
        var shown=VisibleTurns(plan);
        string span=plan.First==plan.Last?$"{plan.First}":$"{plan.First}–{plan.Last}";
        string state=shown==0?"目标在屏外，先定位":$"视野内 {shown}/{plan.Rows.Length} 枚";
        directionCaption.Text=$"改向  ·  tick {span}  ·  {state}  ·  第 2 步";
        directionCaption.Foreground=shown==0?Amber:Mint;
        buttons["pattern-apply"].IsEnabled=shown>0;
        if(shown==0)buttons["pattern-locate"].Content="看目标";
    }
    void OpenDirections(Controller ui){
        if(ui.Pattern!=null)throw new ChartEditException("PREVIEW",DeskCommands.ResolvePattern);
        if(displayed!=session.Doc.View.Key||session.Router.Captured||!ui.Preview.IsEmpty||session.Viewing!=null)
            throw new ChartEditException("STALE","请先结束当前手势或查看，再预览方向");
        canvas.Focus();
        ClosePattern();
        try{
            var next=session.PreviewDirections(displayed);
            shownPattern=next;owner=ui;source=next.Selection;patternRevision=displayed;
            patternSpec=next.Spec;activeClip=session.Clip;
            if(VisibleTurns(next)==0)session.InspectDraft(next,false);
            var groups=next.Rows.GroupBy(c=>(c.After!.Type,c.After.Dir)).Select(g=>
                (g.Key.Type==3?"FLICK ":"ExTAP ")+g.Key.Dir+" × "+g.Count());
            previewStatus.Text=$"只改向，位置和宽度不变  ·  {string.Join("　",groups)}  ·  点「改向」提交，取消保留基础稿";
            previewStatus.Foreground=Mint;
            ToolTip.SetTip(previewStatus,previewStatus.Text);
            patternBar!.IsVisible=true;
            Redraw();
        }catch{ClosePattern();throw;}
    }
}
