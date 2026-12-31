using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AStudio;

internal sealed record GuideView(InputRouter Router,RevisionKey Key,bool Undo,HistoryHint Hint,
    bool Last,double ReturnOrigin,double Origin,double Range)
{
    internal bool HasEnd=>Hint.LastTick>Hint.Tick;
    internal bool OfferEnd=>HasEnd&&!Last;
}

internal sealed partial class DeskSession
{
    GuideView? guideView;

    // This is a view bookmark, never an anchor or an editor command. A manual
    // pan, edit, different document or gesture retires both it and its overlay.
    internal GuideView? Viewing {
        get {
            if(guideView is {} v&&(!ReferenceEquals(Router,v.Router)||Doc.View.Key!=v.Key||
                v.Origin!=Origin||v.Range!=Range||Router.Captured||
                Router.Control.Pattern!=null||!Router.Control.Preview.IsEmpty))guideView=null;
            return guideView;
        }
    }
    internal bool EndViewing(bool restore){
        var v=Viewing;guideView=null;
        if(v==null)return false;
        if(restore)Origin=v.ReturnOrigin;
        return true;
    }
    internal void InspectHistory(RevisionKey key,bool undo){
        RequireReady();
        if(Router.Control.Pattern!=null)throw new ChartEditException("PREVIEW",DeskCommands.ResolvePattern);
        var guide=Doc.Guide(key);
        var hint=(undo?guide.Undo:guide.Redo)??throw new ChartEditException("HISTORY","没有这一侧的历史可查看");
        var last=Viewing;
        bool same=last!=null&&last.Undo==undo&&ReferenceEquals(last.Hint,hint);
        if(same&&!last!.OfferEnd){
            EndViewing(true);
            Notify("已返回查看历史前的视野，谱面未变。");
            return;
        }
        double basis=last?.ReturnOrigin??Origin;
        long tick=same?hint.LastTick:hint.Tick;
        var next=new GuideView(Router,key,undo,hint,same,basis,DeskMotion.Origin(tick,Range),Range);
        guideView=next;Origin=next.Origin;
        string at=same?"末端":next.HasEnd?"起点":"位置";
        string more=next.OfferEnd?"再点看末端，":"";
        Notify($"查看 r{hint.Revision} {at} · tick {tick} · {(undo?"撤销":"重做")}将{hint.Label} · {more}Esc 返回，点击画布退出查看");
    }
}

internal sealed partial class DesktopWindow
{
    void HistoryLocation(bool undo){
        if(patternBar?.IsVisible==true||session.Router.Control.Pattern!=null){
            Update(DeskCommands.ResolvePattern,true);return;
        }
        session.RequireReady();
        canvas.Focus();
        session.InspectHistory(displayed,undo);
    }
}

internal sealed partial class DeskInspector
{
    GuideView? displayedLook;
    Button MakeGuide(bool undo){
        var b=Make(undo?"view-undo":"view-redo","","查看影响范围，保留选区、锚点和编辑历史");
        b.Content=Caption("",11,Soft);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        b.Padding=new Thickness(6,3);
        b.MinHeight=40;
        return b;
    }
    void Guides(Frame frame,bool idle,GuideView? look){
        displayedLook=look;
        var guide=session.Doc.Guide(frame.Key);
        Fill(true,guide.Undo);
        Fill(false,guide.Redo);
        void Fill(bool undo,HistoryHint? hint){
            var b=buttons[undo?"view-undo":"view-redo"];
            b.IsVisible=hint!=null;b.IsEnabled=idle&&hint!=null;
            var text=(TextBlock)b.Content!;
            if(hint==null){
                text.Text="";ToolTip.SetTip(b,null);
                Avalonia.Automation.AutomationProperties.SetName(b,"");
                return;
            }
            bool active=look!=null&&look.Undo==undo;
            string action=undo?"撤销":"重做";
            string verb=active?(look!.OfferEnd?"看末端":"返回"):"查看";
            string title=$"{action}将{hint.Label}  ·  {verb}";
            string tick=active&&look!.Last?$"{hint.LastTick}":$"{hint.Tick}";
            string lanes=hint.Lane==hint.EndLane?$"{hint.Lane:D2}":$"{hint.Lane:D2}–{hint.EndLane:D2}";
            text.Text=$"{title}\nr{hint.Revision}　tick {tick}　X {lanes}";
            text.Foreground=active?Mint:TextInk;
            b.Background=active?Active:Inset;b.BorderBrush=active?Mint:Line;
            var tip=$"原操作 r{hint.Revision} · {hint.Detail}\n查看只改变视野，按 Esc 返回。";
            ToolTip.SetTip(b,tip);
            Avalonia.Automation.AutomationProperties.SetName(b,title+"。"+tip);
        }
    }
}

internal static class GuidePaint
{
    static readonly Pen Present=new(new SolidColorBrush(Color.Parse("#FFE28F")),1.8);
    static readonly Pen Missing=new(new SolidColorBrush(Color.Parse("#84F6FF")),1.7);
    internal static void Draw(DrawingContext dc,Viewport view,GuideView v){
        using var clip=dc.PushClip(new Rect(view.Left-1,view.Top-10,view.Right-view.Left+2,view.Bottom-view.Top+20));
        foreach(var spot in v.Hint.Spots){
            var n=spot.Site;
            if(n.Tick<view.Origin||n.Tick>view.Far)continue;
            double x=view.X(n.X),end=view.X(n.X+n.Width),y=view.Y(n.Tick);
            var color=spot.Restoring?Missing:Present;
            dc.DrawRectangle(null,color,new Rect(x+.5,y-10,Math.Max(1,end-x-1),20),4,4);
            if(spot.Restoring){
                double center=(x+end)/2,w=Math.Min(4,(end-x)/3);
                dc.DrawLine(color,new Point(center-w,y),new Point(center+w,y));
                dc.DrawLine(color,new Point(center,y-4),new Point(center,y+4));
            }
        }
    }
}
