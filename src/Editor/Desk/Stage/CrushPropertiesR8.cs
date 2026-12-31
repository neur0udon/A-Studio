using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AStudio;

internal sealed partial class DesktopWindow {
    static readonly byte[] CrushColorsR8=[0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,35];
    static readonly byte[] CrushSpinsR8=[0,4,5];

    // Participate in the same numeric validation, pending edit and undo
    // transaction as the coordinates. Drafts and other modes have no interval input.
    InkPath ReadCrushIntervalR8(InkPath path){
        if(path.Pen!="crush"||path.CrushInterval is not (>0 and <int.MaxValue))return path;
        var field=coordFormR5?.Children.OfType<Grid>().SelectMany(r=>r.Children)
            .OfType<TextBox>().SingleOrDefault(c=>c.Name=="crushIntervalR8");
        if(field==null)return path;
        if(!uint.TryParse(field.Text?.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out uint value)||
           value is 0 or >=int.MaxValue)
            throw new InvalidDataException("判定间隔须为 1 到 2147483646 的整数。");
        return value==path.CrushInterval?path:path with{CrushInterval=value};
    }

    void AddCrushPropertiesR8(StackPanel stack,CoordEdit110 item,Func<bool> current){
        if(item.Locked||item.Input!=null||item.Action!=null||item.Path is not {Pen:"crush"})return;
        bool syncing=false;
        uint lastInterval=240;
        Grid Row(string text,Control control){
            var label=Label(text,12);
            label.Foreground=SkySoft109;label.VerticalAlignment=VerticalAlignment.Center;
            var row=FillRow108("66,*",label,control);
            stack.Children.Add(row);
            return row;
        }
        ComboBox Menu(string name,string title,string[] labels,Func<InkPath,int,InkPath> change){
            var box=new ComboBox{
                Name=name,HorizontalAlignment=HorizontalAlignment.Stretch,
                MinHeight=28,Height=30,FontSize=14,MaxDropDownHeight=216,
                Padding=new Thickness(7,1),Margin=new Thickness(0,0,5,0),ItemsSource=labels
            };
            Avalonia.Automation.AutomationProperties.SetName(box,"Air Crush "+title);
            Row(title,box);
            box.DropDownOpened+=(_,_)=>{
                if(!current()){box.IsDropDownOpen=false;return;}
                if(directionPickerR7 is {} previous&&previous!=box)previous.IsDropDownOpen=false;
                directionPickerR7=box;
            };
            box.SelectionChanged+=(_,_)=>{
                if(syncing||setting110||writingCoord110||!current())return;
                int index=box.SelectedIndex;
                box.IsDropDownOpen=false;
                try{
                    if((uint)index>=labels.Length)return;
                    FlushCoord110();
                    if(!current()||invalidCoord110||coords110 is not {Path:{Pen:"crush"} path} live||
                       !CoordLive110(live))return;
                    var next=change(path,index);
                    if(next==path)return;
                    writingCoord110=true;
                    StorePath110(live,next);
                    coordStatus110.Text="已保存";coordStatus110.Foreground=Mint;
                }catch(Exception error){
                    coordStatus110.Text="未保存";coordStatus110.Foreground=Amber;
                    RoadReport(error.Message,true);
                }finally{
                    writingCoord110=false;
                    if(current())syncPointsR5?.Invoke();
                }
            };
            return box;
        }
        var mode=Menu("crushModeR8","判定",["逐节点","无判定","仅头","按间隔"],
            (path,i)=>path with{CrushInterval=i switch{0=>null,1=>0u,2=>int.MaxValue,_=>lastInterval}});
        ToolTip.SetTip(mode,"判定模式作用于整条 Air Crush，切回逐节点可恢复原有按键。");
        var interval=AxisEntry108("Air Crush 判定间隔","240");
        interval.Name="crushIntervalR8";
        interval.MinHeight=28;interval.Height=30;interval.FontSize=14;
        interval.Padding=new Thickness(6,2);interval.Margin=new Thickness(0,0,5,0);
        var intervalRow=Row("间隔 t",interval);
        interval.GotFocus+=(_,_)=>{if(current())coordInput110=interval;};
        interval.PropertyChanged+=(_,e)=>{
            if(e.Property==TextBox.TextProperty&&!syncing&&!setting110&&!writingCoord110&&
               current()&&intervalRow.IsVisible)UpdateCoord110(false);
        };
        var color=Menu("crushColorR8","颜色",
            ["正常","红","橙","黄","黄绿","绿","浅蓝","天蓝","钴蓝","蓝","紫罗兰","紫","粉","白","黑","透明"],
            (path,i)=>path with{CrushColor=CrushColorsR8[i]});
        var spin=Menu("crushSpinR8","旋转",["原始","Y 轴","Z 轴"],
            (path,i)=>path with{CrushSpin=CrushSpinsR8[i]});

        void Sync(){
            if(!current()||coords110 is not {Path:{Pen:"crush"} path})return;
            syncing=true;
            try{
                mode.SelectedIndex=path.CrushInterval switch{null=>0,0=>1,int.MaxValue=>2,_=>3};
                color.SelectedIndex=Array.IndexOf(CrushColorsR8,path.CrushColor);
                spin.SelectedIndex=Array.IndexOf(CrushSpinsR8,path.CrushSpin);
                intervalRow.IsVisible=interval.IsVisible=mode.SelectedIndex==3;
                if(intervalRow.IsVisible&&path.CrushInterval is uint saved){
                    lastInterval=saved;
                    // Leave invalid text in place so it can be corrected. A new
                    // card must still show the stored value on first display.
                    if(setting110||!invalidCoord110){
                        string text=saved.ToString(CultureInfo.InvariantCulture);
                        if(interval.Text!=text)interval.Text=text;
                    }
                }
            }finally{syncing=false;}
        }
        // PointControlsR5 owns the first callback. Its hidden checkboxes and
        // these selectors must always refresh from the same published path.
        syncPointsR5+=Sync;
        Sync();
    }
}
