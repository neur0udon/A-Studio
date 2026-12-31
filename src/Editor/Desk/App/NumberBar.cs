using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using System.Globalization;

namespace AStudio;

internal sealed partial class DesktopWindow
{
    readonly TextBox widthInput=NumberField(55),densityInput=NumberField(84);
    TextBox? editingNumber;
    TextBlock? widthLabelR2;
    bool switchingNumber;
    readonly Dictionary<TextBox,FieldClipboard> numberFields=new();
    static TextBox NumberField(int width)=>new(){
        Width=width,Height=30,MinHeight=26,FontSize=14,FontWeight=FontWeight.SemiBold,
        Padding=new Thickness(5,1),VerticalAlignment=VerticalAlignment.Center,
        VerticalContentAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center,
        Foreground=Mint,Background=Ink,BorderBrush=Brush("#41596D"),BorderThickness=new Thickness(1),
        CornerRadius=new CornerRadius(5),AcceptsReturn=false,MaxLength=0
    };
    void AddNumbers(StackPanel tools){
        void Add(TextBox box,string title,string hint){
            var label=Label(title,13);
            if(box==widthInput)widthLabelR2=label;
            label.Margin=new Thickness(box==widthInput?4:10,0,3,0);
            tools.Children.Add(label);
            if(box==widthInput)tools.Children.Add(PlaybackButton("pen-minus","−","减小选中音符或画笔的键宽",26));
            else tools.Children.Add(PlaybackButton("density-less","−","上一档节拍密度，最低每拍 1 格",26));
            tools.Children.Add(box);
            if(box==widthInput)tools.Children.Add(PlaybackButton("pen-plus","＋","增大选中音符或画笔的键宽",26));
            else tools.Children.Add(PlaybackButton("density-more","＋","下一档节拍密度，可切换二分和三连音系列",26));
            Avalonia.Automation.AutomationProperties.SetName(box,title);
            var io=new FieldClipboard(this,box,int.MaxValue,message=>Update(message,true));
            numberFields.Add(box,io);
            box.GotFocus+=(_,_)=>{
                if(switchingNumber||closed)return;
                if(Rolling)PauseRoad();CloseQuick();editingNumber=box;
                box.SelectAll();
            };
            box.LostFocus+=(_,_)=>{
                if(!closed&&editingNumber==box&&!switchingNumber)ApplyNumber(box,false);
            };
            box.AddHandler(KeyDownEvent,(_,e)=>{
                if(e.Handled||keys.Composing||e.KeyModifiers!=KeyModifiers.None)return;
                if(e.Key==Key.Escape){
                    e.Handled=true;ResetNumber(box);FocusEditor();session.Notify(title+"已恢复");return;
                }
                if(e.Key==Key.Enter){
                    e.Handled=true;if(ApplyNumber(box,true))FocusEditor();
                }
            },RoutingStrategies.Tunnel);
        }
        Add(widthInput,"键宽","选中音符时改当前键宽，空选时改画笔。可输入 1 至 16，回车或移开焦点确认，Esc 取消。");
        Add(densityInput,"节拍密度","每拍分成多少格。输入任意正整数，最细可落在每个整数 tick。回车确认，Esc 取消。");
        AddHandler(PointerPressedEvent,GuardNumber,RoutingStrategies.Tunnel);
    }
    internal static string AdjacentDensity(string value,bool more){
        if(!System.Numerics.BigInteger.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var n)||n<1)
            return "4";
        if(n==1)return more?"2":"1";
        var lo=System.Numerics.BigInteger.One<<checked((int)n.GetBitLength()-1);
        var mid=lo+(lo>>1);
        var target=more?(n<mid?mid:lo<<1):(n==lo?(lo==2?1:lo-(lo>>2)):n<=mid?lo:mid);
        return target.ToString(CultureInfo.InvariantCulture);
    }
    void StepDensity(bool more){
        if(switchingNumber||RoadCaptured||overview.Dragging||closed||modal)return;
        if(editingNumber is {} box&&!ApplyNumber(box,true))return;
        var next=AdjacentDensity(prefs.CurrentDensity,more);
        if(next!=prefs.CurrentDensity){
            densityInput.Text=next;
            ApplyNumber(densityInput,false);
        }
        FocusEditor();
    }
    void GuardNumber(object? sender,PointerPressedEventArgs e){
        if(editingNumber is not {} box||closed||switchingNumber||e.Handled)return;
        if(e.Source is Visual v&&(v==box||box.IsVisualAncestorOf(v)))return;
        // A click following an invalid value must not place an unintended note.
        bool valid=ApplyNumber(box,false);
        if(!valid&&e.Source is Visual origin&&
           (origin==road||origin==overview||new[]{"density-less","density-more"}.Any(k=>
            origin==buttons[k]||buttons[k].IsVisualAncestorOf(origin)))){
            e.Handled=true;FocusEditor();
        }
    }
    void SyncNumbers(){
        void Reflect(TextBox input,string text){
            if(editingNumber==input||input.Text==text)return;
            input.Text=text;
            input.CaretIndex=0;
            if(numberFields.TryGetValue(input,out var field))field.ClearHistory();
        }
        Reflect(widthInput,ShownWidth81.ToString(CultureInfo.InvariantCulture));
        Reflect(densityInput,prefs.CurrentDensity);
        densityInput.Watermark=session.Divisions==0?"自由":null;
    }
    void ResetNumber(TextBox box){
        editingNumber=null;
        numberFields[box].ClearHistory();
        SyncNumbers();
    }
    bool ApplyNumber(TextBox box,bool keepInvalid){
        if(switchingNumber||closed)return false;
        switchingNumber=true;
        bool width=box==widthInput;
        try{
            if(numberFields[box].NeedsInput)throw new InvalidDataException("请先完成数字输入。");
            string original=width?ShownWidth81.ToString(CultureInfo.InvariantCulture):prefs.CurrentDensity;
            if(original==box.Text){ResetNumber(box);return true;}
            if(!GridDensity.TryNumber(box.Text,out var digits,out int value)||width&&value>16)
                throw new InvalidDataException(width?"键宽请输入 1 到 16 的整数。":"节拍密度请输入大于零的整数。");
            if(session.Router.Captured||!session.Router.Control.Preview.IsEmpty||session.Router.Control.Pattern!=null||
               patternBar?.IsVisible==true||session.Viewing!=null||modal)
                throw new InvalidOperationException("请先完成或取消当前预览，再修改参数。");
            bool saved=true;
            if(width){
                if(!ApplySelectedWidth81(value)&&value!=session.Width)Configure(value,session.Divisions,session.Kind);
            }else if(original!=digits){
                var next=session.ProjectPin(value);
                saved=prefs.SaveNumbers(session.Router,session.Width,value,digits);
                if(next is {} point)session.SetGridPin(point);
                else if(!session.CursorPinned)session.Cursor=null;
            }
            if(ViewingRoad){
                roadWidth=session.Width;
                if(!width&&road.Data is {} data)data.Divisions=session.Divisions;
            }
            ResetNumber(box);
            bool fine=!width&&session.Doc.Signatures.Any(m=>GridDensity.Fine(m.Bottom,value));
            var number=digits.Length>18?digits.Length+" 位正整数":digits;
            if(!saved)Update("已按每 tick 吸附。输入超出设置文件容量，重开后仅保留每 tick 精度。",true);
            else if(ViewingRoad)Redraw();
            else session.Notify(width?$"键宽 {value} 轨  ·  对新放置的音符生效":
                $"节拍密度 {number}  ·  "+(fine?"不足 1 tick 的分格按最近的整数 tick 落点":"每拍按此数量等分"));
            return true;
        }catch(Exception ex){
            if(keepInvalid){editingNumber=box;box.SelectAll();}
            else ResetNumber(box);
            Update(ex.Message+(keepInvalid?"":" 已恢复原值。"),true);
            return false;
        }finally{switchingNumber=false;}
    }
}
