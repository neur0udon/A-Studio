using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Automation;

namespace AStudio;
internal sealed partial class DesktopWindow
{
    static readonly int[] laneCounts=[2,4,8,16,32];
    readonly DeskDivider divider=new();
    readonly ComboBox dividerPicker=new(){
        Width=96,MinHeight=28,Height=30,FontSize=12,
        MaxDropDownHeight=342,VerticalAlignment=VerticalAlignment.Center
    };

    Control LaneGroups(){
        var panel=Row(6);
        panel.Children.Add(Label("分割线",12,Soft));
        dividerPicker.ItemsSource=laneCounts.Select(n=>$"{n} 等分").ToArray();
        dividerPicker.SelectedIndex=Array.IndexOf(laneCounts,divider.M);
        AutomationProperties.SetName(dividerPicker,"透视分割线");
        road.ConfigureDividers(divider.M);
        dividerPicker.SelectionChanged+=(_,_)=>{
            int i=dividerPicker.SelectedIndex;
            if(closed||i<0||i>=laneCounts.Length)return;
            int m=laneCounts[i];
            if(m==divider.M)return;
            bool saved=divider.TrySave(m);
            road.ConfigureDividers(divider.M);
            if(saved)RefreshRoad();
            else TransportWarning(divider.Notice);
            if(ViewingRoad&&!dividerPicker.IsDropDownOpen)road.Focus();
        };
        dividerPicker.DropDownClosed+=(_,_)=>{if(ViewingRoad&&!closed)road.Focus();};
        panel.Children.Add(dividerPicker);
        return panel;
    }
}
