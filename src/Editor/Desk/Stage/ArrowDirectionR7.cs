using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
namespace AStudio;

internal sealed partial class DesktopWindow {
    ComboBox? directionPickerR7;

    string? FacingR7(CoordEdit110 item){
        if(!item.Sky||item.Input!=null||item.Action!=null)return null;
        if(item.Path is {} path)return ArrowGlyph.Valid(path.Pen)?path.Pen:null;
        return road.Data?.ArrowDirectionR7(item.Row) is {} dir?"arrow-"+dir:null;
    }

    void CloseDirectionOutsideR7(object? sender,PointerPressedEventArgs e){
        if(directionPickerR7 is not {IsDropDownOpen:true} picker)return;
        // A popup can live in another top level or in an overlay on this one.
        if(e.Source is Visual source&&(source==picker||picker.IsVisualAncestorOf(source)||
            source is ComboBoxItem||source.GetVisualAncestors().Any(v=>v is ComboBoxItem)))return;
        picker.IsDropDownOpen=false;
    }

    ComboBox CreateDirectionR7(CoordEdit110 initial,string pen,Func<bool> current){
        var picker=directionPickerR7=new ComboBox{
            Name="airDirection110",HorizontalAlignment=HorizontalAlignment.Stretch,
            MinHeight=28,Height=30,FontSize=14,MaxDropDownHeight=156,
            Margin=new Thickness(0,0,5,0),Padding=new Thickness(7,1),
            ItemsSource=new[]{"左斜","正向","右斜"},SelectedIndex=ArrowGlyph.Side(pen),
            IsEnabled=!initial.Locked
        };
        Avalonia.Automation.AutomationProperties.SetName(picker,"方向");
        bool syncing=false;
        void Sync(){
            if(!current()||coords110 is not {} card||FacingR7(card) is not {} saved)return;
            syncing=true;
            try{picker.SelectedIndex=ArrowGlyph.Side(saved);}
            finally{syncing=false;}
        }
        picker.SelectionChanged+=(_,_)=>{
            if(setting110||syncing||writingCoord110||!current())return;
            picker.IsDropDownOpen=false;
            int side=picker.SelectedIndex;
            if((uint)side>2||initial.Locked){Sync();return;}
            // The user may choose a direction before the numeric debounce.
            // Flush first and then bind to the current revision of the card.
            FlushCoord110();
            if(!current()||invalidCoord110||coords110 is not {} item||!CoordLive110(item)||
                FacingR7(item) is not {} old||ArrowGlyph.Side(old)==side){Sync();return;}
            writingCoord110=true;
            try{
                if(item.Path is {} arrow){
                    var changed=arrow with{Pen=ArrowGlyph.Code(ArrowGlyph.Rise(arrow.Pen),side)};
                    StorePath110(item,changed);
                }else StoreNativeArrowR8(item,lean:side-1);
                coordStatus110.Text="已保存";coordStatus110.Foreground=Mint;
            }catch(Exception error){
                coordStatus110.Text="未保存";coordStatus110.Foreground=Amber;
                RoadReport(error.Message,true);Sync();
            }finally{writingCoord110=false;}
        };
        return picker;
    }
}
