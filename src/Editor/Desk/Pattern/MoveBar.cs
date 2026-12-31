using Avalonia.Controls;
namespace AStudio;

internal sealed partial class DesktopWindow
{
    readonly TextBlock moveTarget=Label("",13,Mint);

    void StartMove(Controller ui)
    {
        if(session.Router.Captured||!ui.Preview.IsEmpty||displayed!=session.Doc.View.Key)
            throw new ChartEditException("CAPTURE","请先结束拖动或微调");
        if(ui.Selection.IsEmpty)throw new ChartEditException("EMPTY","请先选中要移动的短键");
        if(session.Pin is not {} point)
            throw new ChartEditException("ORIGIN","请输入 tick@轨道 并按回车，或在谱面用 Alt + 右键指定锚点");
        ClosePattern();
        owner=ui;source=ui.Selection;patternRevision=displayed;
        patternBar!.IsVisible=true;
        canvas.Focus();
        PreviewMove(point);
    }

    // A new exact location or a right click always replaces the old preview.
    // A failed attempt must not leave its predecessor applicable.
    void PreviewMove(ChartPoint point)
    {
        var ui=session.Router.Control;
        if(owner!=ui||source!=ui.Selection||displayed!=patternRevision||
            patternRevision!=session.Doc.View.Key||session.Pin!=point){
            ClosePattern();
            throw new ChartEditException("STALE","选区或锚点已变，请重新预览");
        }
        shownPattern=null;viewingEnd=null;canRelocate=false;
        moveTarget.Text=$"移动选区　→　tick {point.Tick}　X {point.Lane:D2}";
        patternSpec=new RepeatSpec(1,0,0,session.Divisions){Destination=point};
        try{
            var candidate=shownPattern=ui.PlanPattern(patternRevision,patternSpec);
            var row=candidate.Rows[0];
            long dt=row.After!.Tick-row.Before!.Tick;
            int dx=row.After.X-row.Before.X;
            previewStatus.Foreground=Mint;
            previewStatus.Text=$"预览 {candidate.Rows.Length} 枚　·　时间 {dt:+0;-0;0} tick　·　轨道 {dx:+0;-0;0}　·　回车或 Alt + 右键更换目标，应用后整组移动";
        }catch(ChartEditException e){
            previewStatus.Foreground=Amber;
            previewStatus.Text=(e.Code=="NO_CHANGE"?"锚点与选区起点相同。":DeskCommands.Message(e.Code,e.Message))+"　·　没有移动，重新定位可再试";
        }catch{
            ClosePattern();throw;
        }
        ToolTip.SetTip(previewStatus,previewStatus.Text);Redraw();
    }
}
