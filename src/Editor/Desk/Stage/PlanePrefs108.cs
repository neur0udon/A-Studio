using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow {
    const string SampleX108="-4>20/0.5";
    const string SampleZ108="-2>10/0.5;0.1";
    static Button PanelKey108(string text,bool primary=false)=>new(){
        Content=text,Height=30,Padding=new Thickness(12,2),FontSize=13,
        HorizontalContentAlignment=HorizontalAlignment.Center,
        Background=primary?Mint:ButtonBlue,Foreground=primary?Ink:Text,CornerRadius=new CornerRadius(5)
    };
    static TextBox AxisEntry108(string label,string sample){
        var field=new TextBox{FontSize=15,MinHeight=35,Padding=new Thickness(9,6),MaxLength=1024,
            FontFamily=EditorFonts.Family,Background=Ink,Foreground=Text,
            VerticalContentAlignment=VerticalAlignment.Center,Watermark=sample,BorderBrush=Brush("#49647D")};
        Avalonia.Automation.AutomationProperties.SetName(field,label);
        return field;
    }
    readonly Button skyButton108=PanelKey108("网格参数"),applySky108=PanelKey108("确定",true),
        cancelSky108=PanelKey108("取消"),presetSky108=PanelKey108("填入示例"),defaultSky108=PanelKey108("恢复默认");
    readonly TextBox skyX108=AxisEntry108("X 水平坐标","0>16/1"),skyZ108=AxisEntry108("Z 高度","0>8/1");
    readonly TextBlock axisXInfo108=Label("",12),axisZInfo108=Label("",12);
    readonly Border skyCover108=new(){IsVisible=false,Background=Brush("#A6000812")};
    bool settingSky108;
    Button SkyButton108(){
        skyButton108.Focusable=false;skyButton108.Height=28;skyButton108.Padding=new Thickness(6,1);
        skyButton108.Click+=(_,_)=>OpenSkySettings108();
        return skyButton108;
    }
    void SyncSkySettings108(){
        road.XAxis108=prefs.SkyX108 is {} x?SkyAxis108.Parse(x,16):null;
        road.ZAxis108=prefs.SkyZ108 is {} z?SkyAxis108.Parse(z,8):null;
        bool configured=road.XAxis108!=null||road.ZAxis108!=null;
        skyButton108.Foreground=configured?Mint:Text;
    }
    void AddSkySettings108(Grid view){
        var content=new StackPanel{Spacing=10};
        var title=Label("网格参数",20);
        title.FontWeight=FontWeight.SemiBold;title.Foreground=Text;content.Children.Add(title);
        var units=Label("X 的两端限定键的边界。Z 表示高度。地面物件可在参数栏指定中心 X。",13);
        units.TextWrapping=TextWrapping.Wrap;units.Foreground=Soft;units.Margin=new Thickness(0,0,0,7);content.Children.Add(units);
        void Field(string label,TextBox input,TextBlock detail){
            var row=new Grid{ColumnDefinitions=new("38,*")};
            var tag=Label(label,17);tag.Foreground=Mint;tag.FontWeight=FontWeight.Bold;
            row.Children.Add(tag);Grid.SetColumn(input,1);row.Children.Add(input);content.Children.Add(row);
            detail.Margin=new Thickness(38,-5,0,3);detail.TextWrapping=TextWrapping.Wrap;
            content.Children.Add(detail);
            input.TextChanged+=(_,_)=>{if(skyCover108.IsVisible&&!settingSky108)ReadSkyInputs108();};
        }
        Field("X",skyX108,axisXInfo108);Field("Z",skyZ108,axisZInfo108);
        var syntax=Label("起点>终点/步长    ·    ; 加点    ·    | 合并范围    ·    @ 指定步长原点",13);
        syntax.Foreground=Soft;content.Children.Add(syntax);
        var buttons108=new Grid{ColumnDefinitions=new("Auto,*,Auto"),Margin=new Thickness(0,8,0,0)};
        var left=Row(7);left.Children.Add(presetSky108);left.Children.Add(defaultSky108);
        var right=Row(7);right.Children.Add(cancelSky108);right.Children.Add(applySky108);
        Grid.SetColumn(right,2);buttons108.Children.Add(left);buttons108.Children.Add(right);content.Children.Add(buttons108);
        skyCover108.Child=new Border{Width=586,Padding=new Thickness(24,22),CornerRadius=new CornerRadius(10),
            Background=PanelBlue,BorderBrush=Brush("#405E75"),BorderThickness=new Thickness(1),Child=content,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        Grid.SetRowSpan(skyCover108,5);skyCover108.ZIndex=50;view.Children.Add(skyCover108);
        KeyboardNavigation.SetTabNavigation(skyCover108,KeyboardNavigationMode.Cycle);
        skyCover108.AddHandler(KeyDownEvent,(_,e)=>{
            if(e.Key==Key.Escape){e.Handled=true;CloseSkySettings108(false);}
            else if(e.Key==Key.Enter){e.Handled=true;CloseSkySettings108(true);}
        },RoutingStrategies.Tunnel);
        presetSky108.Click+=(_,_)=>FillAxes108(SampleX108,SampleZ108);
        defaultSky108.Click+=(_,_)=>FillAxes108(null,null);
        cancelSky108.Click+=(_,_)=>CloseSkySettings108(false);
        applySky108.Click+=(_,_)=>CloseSkySettings108(true);
    }
    string DefaultX91=>road.Groups==32?"0>16/0.5":"0>16/1";
    const string DefaultZ91="0>8/1";
    void FillAxes108(string? x,string? z){
        settingSky108=true;
        try{skyX108.Text=x??DefaultX91;skyZ108.Text=z??DefaultZ91;}
        finally{settingSky108=false;}
        ReadSkyInputs108();
    }
    bool ReadSkyInputs108(){
        bool Check(TextBox editor,TextBlock detail,int unit,string? stored){
            try{
                var raw=editor.Text?.Trim()??"";
                string normal=unit==16?DefaultX91:DefaultZ91;
                var spec=stored!=null&&raw==SkyAxis108.Display(stored,unit,normal)?
                    SkyAxis108.Parse(stored,unit):SkyAxis108.ParseInput813(raw,unit);
                detail.Foreground=Soft;
                if(unit==16){
                    var span=spec.Centres(roadWidth);
                    if(span.Length==0){
                        detail.Foreground=Amber;
                        detail.Text=$"当前键宽 {roadWidth} 放不下，应用后请减小键宽。";
                    }else detail.Text=$"边界 {spec.Min:0.######} 至 {spec.Max:0.######}    ·    键宽 {roadWidth} 的中心范围 {span[0]:0.######} 至 {span[^1]:0.######}";
                }else detail.Text=$"高度 {spec.Min:0.######} 至 {spec.Max:0.######}    ·    {spec.Stops.Length} 个吸附位置";
                return true;
            }catch(FormatException ex){
                detail.Foreground=Amber;detail.Text=ex.Message;return false;
            }
        }
        bool ok=Check(skyX108,axisXInfo108,16,prefs.SkyX108)&Check(skyZ108,axisZInfo108,8,prefs.SkyZ108);
        return applySky108.IsEnabled=ok;
    }
    void OpenSkySettings108(){
        LeaveFieldR5();
        if(!CanEditRoad||RoadCaptured||overview.Dragging||modal||closed)return;
        ClearBrushHover();keys.Cancel();CloseArrowMenu();modal=true;
        skyCover108.IsVisible=true;FillAxes108(SkyAxis108.Display(prefs.SkyX108,16,DefaultX91),
            SkyAxis108.Display(prefs.SkyZ108,8,DefaultZ91));
        skyX108.Focus();skyX108.SelectAll();
    }
    void CloseSkySettings108(bool commit){
        if(!skyCover108.IsVisible)return;
        if(commit){
            if(!ReadSkyInputs108())return;
            try{
                static string? Input(TextBox editor,string? saved,int unit,string fallback){
                    var raw=editor.Text!.Trim();
                    if(raw==fallback)return null;
                    if(raw==SkyAxis108.Display(saved,unit,fallback))return saved;
                    return SkyAxis108.Store(raw);
                }
                string? x=Input(skyX108,prefs.SkyX108,16,DefaultX91),z=Input(skyZ108,prefs.SkyZ108,8,DefaultZ91);
                if(x!=prefs.SkyX108||z!=prefs.SkyZ108){
                    prefs.SaveSky108(StageRouter,x,z);
                    SyncSkySettings108();
                    cachedBar110=null;
                }
            }catch(Exception ex){
                axisZInfo108.Foreground=Amber;axisZInfo108.Text="未保存 · "+ex.Message;return;
            }
        }
        skyCover108.IsVisible=false;modal=false;RefreshRoad();FocusEditor();
    }
}
