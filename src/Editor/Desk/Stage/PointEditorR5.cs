using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AStudio;

internal sealed partial class DesktopWindow {
    Action? syncPointsR5;
    void PointControlsR5(StackPanel stack,CoordEdit110 item,Func<bool> current){
        if(item.Path is not {Pen:"line" or "airhold" or "crush" or "slide" or "hold"} original)return;
        bool action=original.Pen is "line" or "airhold";
        var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=18};
        bool syncing=false;
        CheckBox Make(bool tail){
            var box=new CheckBox{
                Name=tail?"noteEndR5":"noteStartR5",IsThreeState=false,
                Content=action&&tail?"终点 Action":tail?"终点按键":item.B==null?"判定按键":"起点按键",
                MinHeight=27,Height=28,VerticalAlignment=VerticalAlignment.Center,FontSize=13
            };
            ToolTip.SetTip(box,action&&tail?"切换整条线终点的 Action，保留其它 Action。":
                "关闭后保留轨迹，此点不再显示按键、发出按键音或计入点判定。");
            box.IsCheckedChanged+=(_,_)=>{
                if(syncing||setting110||writingCoord110||!current())return;
                bool enabled=box.IsChecked==true;
                try{
                    FlushCoord110();
                    if(!current()||invalidCoord110||coords110 is not {Path:{} path} live||!CoordLive110(live))return;
                    int i=live.Start+(tail?1:0);
                    bool contact=i==0&&(path.SharedHead813||SharedCaps813.CanShare(book.Current,path));
                    var next=contact?SharedCaps813.Set(path,!enabled):NotePointR5.Set(path,i,enabled);
                    if(ReferenceEquals(next,path))return;
                    writingCoord110=true;
                    StorePath110(live,next);
                    coordStatus110.Text="已保存";coordStatus110.Foreground=Mint;
                }catch(Exception error){
                    coordInfo110.Text=error.Message;coordInfo110.Foreground=Amber;
                    coordStatus110.Text="未保存";coordStatus110.Foreground=Amber;
                }finally{
                    writingCoord110=false;
                    if(current())syncPointsR5?.Invoke();
                }
            };
            row.Children.Add(box);
            return box;
        }
        var a=Make(false);
        var b=item.B==null?null:Make(true);
        void Refresh(){
            if(!current()||coords110 is not {Path:{} path} live)return;
            syncing=true;
            try{
                void Sync(CheckBox? box,int i){
                    if(box==null)return;
                    var value=i==0&&(path.SharedHead813||SharedCaps813.CanShare(book.Current,path))
                        ?!path.SharedHead813&&!path.Nodes[0].Guide:NotePointR5.Value(path,i);
                    box.IsVisible=value.HasValue;
                    box.IsChecked=value==true;
                    box.Foreground=value==true?Mint:Text;
                }
                Sync(a,live.Start);
                Sync(b,live.Start+1);
                row.IsVisible=a?.IsVisible==true||b?.IsVisible==true;
            }finally{syncing=false;}
        }
        stack.Children.Add(row);
        syncPointsR5=Refresh;
        Refresh();
    }
}
