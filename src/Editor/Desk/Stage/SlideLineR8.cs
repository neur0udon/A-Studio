using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // Like the easing, the centre stripe belongs to the incoming segment.
    // Guide controls the key at a vertex and is deliberately independent.
    void AddSlideLineR8(StackPanel stack,CoordEdit110 item,Func<bool> current){
        if(item.Locked||item.Input!=null||item.Action!=null||item.Path is not {Pen:"slide",Nodes.Length:>=2})return;
        var box=new CheckBox{
            Name="slideLineR8",Content="中线",IsThreeState=false,FontSize=14,
            VerticalAlignment=VerticalAlignment.Center,MinHeight=26,Height=30
        };
        ToolTip.SetTip(box,"单击切换选中段的中线，Shift + 单击应用到整条 Slide。");
        if(stack.Children.OfType<CheckBox>().FirstOrDefault(c=>c.Name=="noteEx110") is {} ex){
            int index=stack.Children.IndexOf(ex);
            stack.Children.RemoveAt(index);
            var options=new StackPanel{Orientation=Orientation.Horizontal,Spacing=18};
            options.Children.Add(ex);options.Children.Add(box);
            stack.Children.Insert(index,options);
        }else stack.Children.Add(box);
        bool syncing=false;
        bool Whole(CoordEdit110 live,InkPath path)=>live.Last>=0||
            road.Marked.Contains(path.Id)&&road.Parts.First(path.Id)<0;
        void Sync(){
            if(!current()||coords110 is not {Path:{Pen:"slide"} path} live)return;
            syncing=true;
            try{
                bool visible=!path.Nodes[live.Start+1].HideLineR8;
                bool mixed=Whole(live,path)&&path.Nodes.Skip(1).Any(n=>n.HideLineR8==visible);
                box.IsChecked=mixed?null:visible;
                box.Foreground=mixed?Amber:visible?Mint:Text;
            }finally{syncing=false;}
        }
        void Save(bool show,bool all){
            if(syncing||setting110||writingCoord110||!current())return;
            try{
                FlushCoord110();
                if(!current()||invalidCoord110||coords110 is not {Path:{Pen:"slide"} path} live||!CoordLive110(live))return;
                all|=Whole(live,path);
                int start=all?1:live.Start+1,end=all?path.Nodes.Length-1:start;
                var nodes=(PenNode[])path.Nodes.Clone();
                bool changed=false;
                for(int i=start;i<=end;i++){
                    if(nodes[i].HideLineR8!=show)continue;
                    nodes[i]=nodes[i] with{HideLineR8=!show};
                    changed=true;
                }
                if(!changed)return;
                writingCoord110=true;
                StorePath110(live,path with{Nodes=nodes});
                coordStatus110.Text="已保存";coordStatus110.Foreground=Mint;
            }catch(Exception error){
                coordInfo110.Text=error.Message;coordInfo110.Foreground=Amber;
                coordStatus110.Text="未保存";coordStatus110.Foreground=Amber;
            }finally{
                writingCoord110=false;
                if(current())Sync();
            }
        }
        box.IsCheckedChanged+=(_,_)=>Save(box.IsChecked==true,false);
        box.AddHandler(InputElement.PointerPressedEvent,(_,e)=>{
            if(!e.KeyModifiers.HasFlag(KeyModifiers.Shift)||!e.GetCurrentPoint(box).Properties.IsLeftButtonPressed)return;
            e.Handled=true;
            Save(box.IsChecked!=true,true);
        },RoutingStrategies.Tunnel);
        syncPointsR5+=Sync;
        Sync();
    }
}
