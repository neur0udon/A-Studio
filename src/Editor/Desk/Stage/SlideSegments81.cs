using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AStudio;

internal sealed partial class DesktopWindow {
    void AddSlideSegments81(StackPanel stack,CoordEdit110 item,Func<bool> current){
        if(item.Locked||item.Input!=null||item.Last>=0||
            item.Path is not {Pen:"slide",Nodes.Length:>2} path)return;
        var caption=Label("段落",12);
        caption.VerticalAlignment=VerticalAlignment.Center;
        caption.Foreground=SkySoft109;
        var picker=new ComboBox{
            Name="slideParts81",HorizontalAlignment=HorizontalAlignment.Stretch,
            MinHeight=28,Height=30,FontSize=12,MaxDropDownHeight=190,
            Padding=new Thickness(6,1),Margin=new Thickness(0,0,5,0)
        };
        Avalonia.Automation.AutomationProperties.SetName(picker,"段落，起止时间、中心 X 和键宽");
        var row=FillRow108("42,*",caption,picker);
        stack.Children.Add(row);
        bool syncing=false;
        static string PointText(PenNode p)=>$"{AirUnits110.Clock(p.Tick)}  {AirUnits110.Number(p.AxisX)}×{p.Width}";
        void Sync(){
            if(!current()||coords110 is not {Path:{Pen:"slide"} source} live||source.Id!=path.Id)return;
            syncing=true;
            try{
                int count=source.Nodes.Length-1;
                row.IsVisible=count>1;
                picker.IsDropDownOpen=false;
                if(count<=1){picker.ItemsSource=null;return;}
                picker.ItemsSource=Enumerable.Range(0,count).Select(i=>
                    $"#{i+1}  ·  {PointText(source.Nodes[i])}  →  {PointText(source.Nodes[i+1])}").ToArray();
                picker.SelectedIndex=live.Start;
                ToolTip.SetTip(picker,$"第 {live.Start+1} / {count} 段 · 时间 t、中心 X × 键宽 · 点选定位起点");
            }finally{syncing=false;}
        }
        void Choose(int part){
            if(syncing||setting110||writingCoord110||!current()||part<0)return;
            picker.IsDropDownOpen=false;
            int size=picker.ItemCount;
            FlushCoord110();
            // Editing one side of a shared point can split a chain. Never
            // redirect a click from the old list to a different segment.
            if(!current()||invalidCoord110||coords110 is not {Path:{Pen:"slide"} active} live||
                !CoordLive110(live)||active.Id!=path.Id||active.Nodes.Length!=size+1||part>=size){
                Sync();return;
            }
            long tick=active.Nodes[part].Tick;
            SeekRoad(tick);
            if(!current()||!CoordLive110(live))return;
            SelectPath(active);
            OpenSegment110(active,part,0,beat:tick);
        }
        picker.DropDownOpened+=(_,_)=>{
            if(!current()){picker.IsDropDownOpen=false;return;}
            if(directionPickerR7 is {} old&&old!=picker)old.IsDropDownOpen=false;
            directionPickerR7=picker;
        };
        picker.SelectionChanged+=(_,_)=>Choose(picker.SelectedIndex);
        // Re-selecting the current row should seek too. A click on the
        // header, scrollbar or outside the popup only dismisses it.
        picker.AddHandler(InputElement.PointerReleasedEvent,(_,e)=>{
            if(!current()||!picker.IsDropDownOpen||e.InitialPressMouseButton!=MouseButton.Left||
                e.Source is not Visual v)return;
            var entry=v as ComboBoxItem??v.GetVisualAncestors().OfType<ComboBoxItem>().FirstOrDefault();
            int i=picker.SelectedIndex;
            if(i<0||entry==null||!ReferenceEquals(entry,picker.ContainerFromIndex(i)))return;
            Dispatcher.UIThread.Post(()=>{if(current()&&picker.SelectedIndex==i)Choose(i);});
        },RoutingStrategies.Tunnel);
        // A popup's own ScrollViewer handles wheel input first. Prevent
        // propagation into the timeline and changes to a collapsed combo.
        picker.AddHandler(InputElement.PointerWheelChangedEvent,(_,e)=>{
            if(!picker.IsDropDownOpen)e.Handled=true;
        },RoutingStrategies.Tunnel);
        picker.AddHandler(InputElement.PointerWheelChangedEvent,(_,e)=>e.Handled=true,RoutingStrategies.Bubble);
        syncPointsR5+=Sync;
        Sync();
    }
}
