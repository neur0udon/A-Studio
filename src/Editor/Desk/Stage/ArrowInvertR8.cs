using Avalonia.Controls;
using Avalonia.Layout;
namespace AStudio;

internal sealed partial class DesktopWindow {
    // A native Up remains one record and one judgement. Keep its other
    // properties even if a pending coordinate edit just moved the anchor.
    void StoreNativeArrowR8(CoordEdit110 item,int? lean=null,bool? inverted=null){
        if(session.HasUnsaved||checkpoint.StorageFault)checkpoint.Flush();
        book.LanesR6.TryGetValue(item.Row,out var style);
        book.SetOffsetR6(session,new PathBook.OffsetR6(item.Row,style.Units){
            Lean=lean??style.Lean,Inverted=inverted??style.Inverted
        });
        coords110=item with{Serial=book.Serial};
        AttachPaths();
        RefreshRoadTools();
    }

    bool InvertedR8(CoordEdit110 item)=>item.Path?.Inverted??(road.Data?.ArrowInvertedR8(item.Row)==true);
    CheckBox CreateInvertR8(CoordEdit110 initial,Func<bool> current){
        var box=new CheckBox{
            Name="airInvertR8",Content="反色",IsChecked=InvertedR8(initial),IsThreeState=false,
            IsEnabled=!initial.Locked,Focusable=false,IsTabStop=false,
            VerticalAlignment=VerticalAlignment.Center,MinHeight=26,Height=30,FontSize=14,
            Foreground=Text
        };
        Avalonia.Automation.AutomationProperties.SetName(box,"当前 AIR 箭头反色");
        ToolTip.SetTip(box,"交换绿色和粉色，保持箭头方向不变");
        bool syncing=false;
        box.IsCheckedChanged+=(_,_)=>{
            if(syncing||setting110||writingCoord110||!current())return;
            bool enable=box.IsChecked==true;
            try{
                if(initial.Locked)return;
                FlushCoord110();
                if(!current()||invalidCoord110||coords110 is not {} item||item.Locked||
                   !CoordLive110(item)||FacingR7(item)==null||InvertedR8(item)==enable)return;
                writingCoord110=true;
                if(item.Path is {} path)StorePath110(item,path with{Inverted=enable});
                else StoreNativeArrowR8(item,inverted:enable);
                coordStatus110.Text="已保存";coordStatus110.Foreground=Mint;
            }catch(Exception ex){
                coordStatus110.Text="未保存";coordStatus110.Foreground=Amber;
                RoadReport(ex.Message,true);
            }finally{
                writingCoord110=false;
                if(current()&&coords110 is {} live){
                    syncing=true;
                    try{box.IsChecked=InvertedR8(live);}
                    finally{syncing=false;}
                }
            }
        };
        return box;
    }
}
