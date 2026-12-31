using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Primitives;
using Plan = AStudio.DeskExports.ExchangePlanR8;

namespace AStudio;

// A revision changes when a user fixes a row. Keep the reading position
// with the open chart, without persisting it to the chart or undo history.
internal sealed partial class DeskSession {
    internal sealed record ExchangePosition(double Offset,int Index,MargreteIssue Issue,double Inset);
    internal readonly Dictionary<string,ExchangePosition> ExchangePositions=new();
    internal readonly HashSet<string> ShowExchangeConversions=new();
}

internal sealed partial class DesktopWindow
{
    internal sealed record ExchangeChoiceR8(Plan? Plan,long? Tick=null,bool Hdd=false);
    async void ShowMargreteR8(){
        if(closed||modal)return;
        try{
            ApplyDelay();FlushCoord110();
            if(invalidCoord110&&coordCard110.IsVisible)
                throw new InvalidOperationException("请先修正属性栏内未保存的数字。");
            if(trail!=null||sliceTick!=null||pathGrip!=null||sliceEdit!=null||session.Router.Captured)
                throw new InvalidOperationException("请先完成或取消正在绘制的线段。");
            if(session.Viewing!=null||session.Router.Control.Pattern!=null||!session.Router.Control.Preview.IsEmpty)
                throw new InvalidOperationException("请先退出历史查看，或完成当前预览。");
            checkpoint.Flush();
            modal=true;
            PrepareCopy();
            var dialog=new MargreteDialogR8(session,book);
            var answer=await dialog.ShowDialog<ExchangeChoiceR8?>(this);
            if(closed||answer==null)return;
            if(answer.Tick is {} tick){
                SeekRoad(tick);
                session.Notify($"已定位到 {tick} t，未写出文件。");return;
            }
            if(answer.Plan is {} plan){
                if(answer.Hdd){
                    if(loadingSong)throw new InvalidOperationException("请等音频载入完成再导出。");
                    var hdd=new HddDialog816(plan.HddSnapshot(session,book),sound813,exports,prefs,
                        session.Track,CaptionTrack(session.Track));
                    await hdd.ShowDialog(this);
                    if(hdd.Result is {} result){
                        lastPath=result.Package;
                        session.Notify((result.InstallError!=null?"曲包已导出，未安装":result.Installed==null?"已导出 HDD 曲包":"已安装自制曲包")+
                            $"  ·  {result.Total} 判定  ·  "+Path.GetFileName(result.Package));
                    }
                    return;
                }
                lastPath=plan.Publish(session,book,exports);
                session.Notify((plan.Result.File==null?"已保存检查报告，未写出谱面":"已保存互通谱面和检查报告")+
                    "  ·  data/exports/"+Path.GetFileName(lastPath));
            }
        }catch(Exception e){session.Error(e);}
        finally{modal=false;if(!closed){Redraw();RefreshRoadContext();FocusEditor();}}
    }

    internal sealed class MargreteDialogR8:Window
    {
        readonly DeskSession session;
        readonly string track;
        DeskSession.ExchangePosition? pending;
        readonly Func<bool,Plan> make;
        Plan plan;
        readonly StackPanel rows=new(){Spacing=6};
        readonly TextBlock summary=Line("",17,Mint);
        readonly TextBlock caption=Line("",13,Soft);
        readonly CheckBox fill=new(){Name="mountBases",Foreground=Text,FontSize=13,MinHeight=30};
        readonly Button details=ActionButton("");
        MargreteIssue[] visibleIssues=[];
        readonly Button submit=ActionButton("",true);
        readonly Button hdd=ActionButton("HDD 曲包…");
        readonly ScrollViewer list=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        static Button ActionButton(string text,bool primary=false)=>new(){
            Content=text,Foreground=primary?Ink:Text,Background=primary?Mint:ButtonBlue,
            FontSize=14,Height=34,Padding=new Thickness(14,3),
            HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center
        };
        static TextBlock Line(string value,double size,IBrush color)=>new(){
            Text=value,TextWrapping=TextWrapping.Wrap,FontSize=size,Foreground=color,LineHeight=size+7
        };
        internal MargreteDialogR8(DeskSession session,PathBook book){
            this.session=session;track=session.Track;
            make=add=>new Plan(session,book,add);plan=make(false);
            Title="Margrete 互通  ·  "+DeskIdentity.Name;Background=Ink;Foreground=Text;
            FontFamily=EditorFonts.Family;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Width=690;MinWidth=540;Height=505;MinHeight=407;
            var body=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,*,Auto,Auto"),RowSpacing=12,Margin=new Thickness(22,18)};
            void Add(Control c,int i){Grid.SetRow(c,i);body.Children.Add(c);}
            var header=new DockPanel();
            var spec=Line((session.ProjectOffset813 is {} ms?$"Offset {ms} ms   ·   ":"")+"MGXC 4   /   2.4.0",12,Soft);
            spec.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(spec,Dock.Right);header.Children.Add(spec);
            header.Children.Add(Line("Margrete 互通",21,Text));Add(header,0);
            var info=new StackPanel{Spacing=2};info.Children.Add(summary);info.Children.Add(caption);
            Add(info,1);
            list.Content=rows;Add(list,2);
            var notes=new StackPanel{Spacing=4};
            notes.Children.Add(fill);
            notes.Children.Add(Line("互通副本和 HDD 曲包保存到 data/exports。原工程不变。",12,Soft));
            Add(notes,3);
            var actions=Row(10);actions.HorizontalAlignment=HorizontalAlignment.Right;
            details.Name="showConversions";
            details.Click+=(_,_)=>{
                RememberPosition();
                if(!session.ShowExchangeConversions.Add(track))session.ShowExchangeConversions.Remove(track);
                Populate();
            };
            actions.Children.Add(details);
            var cancel=ActionButton("返回");cancel.Name="backToChart";
            cancel.Click+=(_,_)=>Close(null);actions.Children.Add(cancel);
            hdd.Name="hddBundle";hdd.Click+=(_,_)=>Close(new ExchangeChoiceR8(plan,Hdd:true));
            actions.Children.Add(hdd);
            submit.Name="writeExchange";submit.Click+=(_,_)=>Close(new ExchangeChoiceR8(plan));
            actions.Children.Add(submit);Add(actions,4);
            Content=body;
            Closing+=(_,_)=>RememberPosition();
            KeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close(null);}};
            fill.IsCheckedChanged+=(_,_)=>{
                try{RememberPosition();plan=make(fill.IsChecked==true);Populate();}
                catch(Exception e){hdd.IsEnabled=submit.IsEnabled=false;summary.Foreground=Amber;summary.Text=e.Message;}
            };
            Populate();
        }
        void RememberPosition(){
            if(pending!=null||list.Viewport.Height<=0)return;
            var items=visibleIssues;
            double y=list.Offset.Y;
            if(y<=0||items.Length==0){
                session.ExchangePositions.Remove(track);
                return;
            }
            int index=0;
            while(index+1<items.Length&&rows.Children[index].Bounds.Bottom<=y)index++;
            session.ExchangePositions[track]=new(y,index,items[index],y-rows.Children[index].Bounds.Y);
        }
        void RestorePosition(object? sender,EventArgs e){
            if(pending is not {} mark||list.Viewport.Height<=0||list.Extent.Height<=0)return;
            list.LayoutUpdated-=RestorePosition;
            pending=null;
            // A different height or a removed warning above the viewport
            // should leave the first visible issue at the same screen Y.
            var items=visibleIssues;
            int nearest=-1;
            for(int i=0;i<items.Length;i++){
                if(items[i]!=mark.Issue)continue;
                if(nearest<0||Math.Abs(i-mark.Index)<Math.Abs(nearest-mark.Index))nearest=i;
            }
            double y=nearest<0?mark.Offset:rows.Children[nearest].Bounds.Y+mark.Inset;
            list.Offset=new Vector(0,Math.Clamp(y,0,Math.Max(0,list.Extent.Height-list.Viewport.Height)));
        }
        void Populate(){
            var result=plan.Result;
            bool ok=result.File!=null;
            bool expanded=session.ShowExchangeConversions.Contains(track);
            details.IsVisible=result.ConversionCount>0;
            details.Content=expanded?"收起明细":$"转换明细 ({result.ConversionCount})";
            visibleIssues=expanded?[..result.Details,..result.Conversions]:result.Details;
            summary.Text=result.Summary;summary.Foreground=ok&&!result.LooseArrows?Mint:Amber;
            caption.Text=$"原谱 {result.Physical} 条   ·   工程层 {result.Paths} 个对象"+
                (result.AddedTaps>0?$"   ·   副本增加 {result.AddedTaps} 个 Tap":"")+
                (visibleIssues.Any(r=>r.Tick>=0)?"   ·   点时间返回谱面定位":"");
            submit.IsEnabled=true;
            hdd.IsEnabled=ok&&result.Output>0&&!result.LooseArrows;
            ToolTip.SetTip(hdd,result.LooseArrows?"请先解决缺少地面挂靠的 AIR，或仅在副本补 Tap。":
                hdd.IsEnabled?"用当前互通副本和已绑定音频生成 2.50 自制曲包。":"请先完成互通检查并确认有可导出的物件。");
            submit.Content=ok?"导出互通副本":"保存检查报告";
            fill.IsVisible=result.Unmounted>0;
            fill.Content=$"仅在互通副本补 {result.Unmounted} 个 Tap 作为 AIR 底键，会增加地面判定";
            rows.Children.Clear();
            if(visibleIssues.Length==0){
                rows.Children.Add(new Border{Background=PanelBlue,CornerRadius=new CornerRadius(6),
                    Padding=new Thickness(16,14),Child=Line("未发现已知的格式冲突。选择「HDD 曲包」生成自制曲目，或导出 .mgxc 供 Margrete 打开。",14,Text)});
            }
            foreach(var issue in visibleIssues){
                var row=new Grid{ColumnDefinitions=new ColumnDefinitions("110,*"),ColumnSpacing=12};
                if(issue.Tick>=0){
                    var time=ActionButton(issue.Tick+" t");
                    time.FontSize=13;time.Height=31;time.Padding=new Thickness(4,1);
                    time.HorizontalAlignment=HorizontalAlignment.Stretch;
                    time.VerticalAlignment=VerticalAlignment.Top;
                    time.Click+=(_,_)=>Close(new ExchangeChoiceR8(null,issue.Tick));
                    row.Children.Add(time);
                }else row.Children.Add(Line("文件",13,Soft));
                var detail=new StackPanel{Spacing=2};
                detail.Children.Add(Line(issue.Label+"  ·  "+issue.Object,12,issue.Error?Amber:issue.Conversion?Soft:Mint));
                detail.Children.Add(Line(issue.Message,13,Text));
                Grid.SetColumn(detail,1);row.Children.Add(detail);
                rows.Children.Add(new Border{Background=PanelBlue,CornerRadius=new CornerRadius(6),
                    Padding=new Thickness(12,9),Margin=new Thickness(0,0,6,0),Child=row});
            }
            int remaining=result.Errors+result.Notices+(expanded?result.ConversionCount:0)-visibleIssues.Length;
            if(remaining>0)rows.Children.Add(Line($"另有 {remaining} 项未展开。",12,Soft));
            list.LayoutUpdated-=RestorePosition;
            pending=session.ExchangePositions.GetValueOrDefault(track);
            if(pending!=null)list.LayoutUpdated+=RestorePosition;
        }
    }
}
