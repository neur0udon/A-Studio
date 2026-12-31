using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AStudio;

// Both views use the same native choices. In particular, legacy Flick N
// must never become Auto merely because an inspector was opened.
internal sealed partial class DeskInspector {
    internal static (Variant Kind,string Text)[] GroundOptionsR8(bool flick)=>
        (flick?Flicks:Extras).Select(o=>(o.Kind,flick?o.Label:o.Label+"  "+o.Description)).ToArray();
}

internal sealed partial class DesktopWindow {
    void AddGroundPropertiesR8(StackPanel stack,CoordEdit110 item,Func<bool> current){
        if(item.Locked||item.Sky||item.Input!=null||item.Action!=null)return;
        Shape? Read(CoordEdit110 card){
            if(card.Path is {} path){
                if(path.Pen is not ("tap" or "hold" or "slide"))return null;
                var kind=path.Ex?Shape.Lookup(2,path.TapEffectR8??2):Variant.Tap;
                var node=path.Nodes[0];
                return kind is {} k?new Shape(k,node.Tick,node.X,node.Width):null;
            }
            var frame=session.Doc.View;
            return frame.Key==card.Key&&(uint)card.Row<frame.Items.Length
                ?frame.Items[card.Row].Reference?.Short:null;
        }
        if(Read(item) is not {Type:1 or 2 or 3} initial||initial.Kind==Variant.Flick)return;
        var ex=inspectorEx; // Slide has already moved this checkbox into its own row.
        if(ex==null&&(initial.Type==1||item.Path!=null))return;
        bool flick=initial.Type==3;
        var options=DeskInspector.GroundOptionsR8(flick);
        string title=flick?"方向":"背景效果";
        var label=Label(title,12);
        label.Foreground=SkySoft109;label.VerticalAlignment=VerticalAlignment.Center;
        var picker=new ComboBox{
            Name="groundPropertyR8",HorizontalAlignment=HorizontalAlignment.Stretch,
            MinHeight=28,Height=30,FontSize=14,MaxDropDownHeight=240,
            Margin=new Thickness(0,0,5,0),Padding=new Thickness(7,1),
            ItemsSource=options.Select(o=>o.Text).ToArray()
        };
        Avalonia.Automation.AutomationProperties.SetName(picker,title);
        var row=FillRow108("66,*",label,picker);
        int slot=stack.Children.Count;
        bool syncing=false;
        void Sync(){
            if(!current()||coords110 is not {} live)return;
            var kind=Read(live)?.Kind;
            int index=Array.FindIndex(options,o=>o.Kind==kind);
            syncing=true;
            try{
                if(index<0){
                    picker.IsDropDownOpen=false;
                    if(directionPickerR7==picker)directionPickerR7=null;
                    stack.Children.Remove(row);
                }else{
                    // Reuse the direction popup's outside-click, focus and playback handling.
                    directionPickerR7=picker;
                    if(!stack.Children.Contains(row))stack.Children.Insert(Math.Min(slot,stack.Children.Count),row);
                }
                picker.SelectedIndex=index;
            }finally{syncing=false;}
        }
        // SetEx can move the selected record to another physical row. Read
        // the card only after the existing EX handler has rebound it.
        if(ex!=null)ex.IsCheckedChanged+=(_,_)=>Sync();
        Sync();
        picker.DropDownOpened+=(_,_)=>{
            if(!current()){picker.IsDropDownOpen=false;return;}
            if(directionPickerR7 is {} previous&&previous!=picker)previous.IsDropDownOpen=false;
            directionPickerR7=picker;
        };
        picker.SelectionChanged+=(_,_)=>{
            if(setting110||syncing||writingCoord110||!current())return;
            int index=picker.SelectedIndex;
            picker.IsDropDownOpen=false;
            if((uint)index>=options.Length){Sync();return;}
            var kind=options[index].Kind;
            FlushCoord110();
            if(!current()||invalidCoord110||coords110 is not {} live||!CoordLive110(live)||
               Read(live) is not {} old||old.Kind==kind||!options.Any(o=>o.Kind==old.Kind)){
                Sync();return;
            }
            writingCoord110=true;
            try{
                if(live.Path is {} path){
                    // The EX head belongs to the path, even when another segment is selected.
                    byte effect=ShortCodes.Get(kind).Direction;
                    StorePath110(live,path with{TapEffectR8=effect==2?null:effect});
                }else{
                    var request=new Request(EditKind.Turn,Kind:kind);
                    var allowed=StageRouter.Control.Can(live.Key,request);
                    if(!allowed.Enabled)throw new InvalidDataException(allowed.Reason);
                    StageCommit(request,live.Key);
                    coords110=live with{Key=session.Doc.View.Key,Serial=book.Serial};
                    checkpoint.Flush();
                }
                coordStatus110.Text="已保存";coordStatus110.Foreground=Mint;
            }catch(Exception error){
                coordStatus110.Text="未保存";coordStatus110.Foreground=Amber;
                RoadReport(error.Message,true);
            }finally{
                writingCoord110=false;
                Sync();SyncCardR5();
            }
        };
    }
}
