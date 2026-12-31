using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace AStudio;

internal sealed class DeskBindingWindow : Window
{
    static readonly (string Caption,string[] Actions)[] Sections=[
        ("播放与画布",["transport.return","transport.pause","tools.select","tools.place","selection.box","tools.width","tools.erase"]),
        ("历史与选区",["history.undo","history.redo","selection.clear"]),
        ("选区操作",["selection.copy","selection.paste","selection.mirror","selection.delete"]),
        ("按住微调",["nudge.left","nudge.right","nudge.up","nudge.down"])
    ];
    static readonly Dictionary<string,string> Labels=new(){
        ["transport.return"]="播放/返回",["transport.pause"]="播放/暂停",
        ["tools.select"]="选择",["tools.place"]="放置",["selection.box"]="框选",
        ["tools.width"]="改宽",["tools.erase"]="擦除",["history.undo"]="撤销",["history.redo"]="重做",
        ["selection.copy"]="复制",["selection.paste"]="粘贴",["selection.delete"]="删除",
        ["selection.clear"]="取消选中",["selection.mirror"]="左右镜像",["nudge.left"]="向左一轨",
        ["nudge.right"]="向右一轨",["nudge.up"]="向前 1 tick",["nudge.down"]="向后 1 tick"
    };
    static IBrush Ink(string color)=>new SolidColorBrush(Color.Parse(color));
    static readonly IBrush Back=Ink("#0C1522"),Surface=Ink("#152231"),Tile=Ink("#24364B"),
        Stroke=Ink("#344A61"),White=Ink("#EFF6FF"),Dim=Ink("#B3C7DB"),Mint=Ink("#7AE3D1"),
        Gold=Ink("#FFD188"),Accent=Ink("#16504D"),Rose=Ink("#FFACAC");
    readonly DeskPrefs prefs;
    readonly DeskPrefs.BindingDraft draft;
    readonly Dictionary<string,Button> keyButtons=[];
    readonly HashSet<Key> captured=[];
    readonly TextBlock count=Caption("",12,Mint,true),message=Caption("",13,Dim);
    readonly Button apply,confirm,stop;
    string? recording;
    (string Action,Chord Key)? pending;
    internal bool Applied {get;private set;}
    internal string ResultText {get;private set;}="已取消键位设置";

    internal DeskBindingWindow(DeskPrefs prefs,InputRouter router){
        FontFamily=EditorFonts.Family;
        this.prefs=prefs;
        draft=new DeskPrefs.BindingDraft(prefs,router);
        Title="键位设置 · "+DeskIdentity.Name;
        RequestedThemeVariant=ThemeVariant.Dark;
        Width=890;Height=694;MinWidth=740;MinHeight=395;
        // Expose the owned dialog as a keyboard target. Keep the owner modal and abort on genuine focus loss.
        ShowInTaskbar=true;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background=Back;Foreground=White;
        var page=new Grid{RowDefinitions=new("Auto,*,Auto,Auto"),Margin=new Thickness(20,16)};
        var heading=new Grid{ColumnDefinitions=new("*,Auto"),Margin=new Thickness(0,0,0,14)};
        var caption=new StackPanel{Spacing=5};
        caption.Children.Add(Caption("键位设置",22,White,true));
        caption.Children.Add(Caption("点击键位录入，Esc 取消。平面和透视共用播放键。播放中按「返回」回到起播点，按「暂停」停在当前拍。",13,Dim));
        Put(heading,caption);Put(heading,count,1);
        Put(page,heading);
        var pairs=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        for(int i=0;i<2;i++){
            var column=new StackPanel{Spacing=12};
            for(int j=0;j<2;j++)column.Children.Add(Group(Sections[i*2+j]));
            Put(pairs,column,i);
        }
        Put(page,new ScrollViewer{Content=pairs,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto},0,1);

        var status=new Grid{ColumnDefinitions=new("*,Auto,Auto"),ColumnSpacing=8};
        confirm=Make("确认替换",Accept,84,true);
        stop=Make("放弃录入",Abort,78);
        Put(status,message);Put(status,confirm,1);Put(status,stop,2);
        Put(page,new Border{Background=Surface,BorderBrush=Stroke,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),
            Child=status,MinHeight=52,Padding=new Thickness(12,8),Margin=new Thickness(0,12,0,10)},0,2);

        var footer=new Grid{ColumnDefinitions=new("Auto,*,Auto,Auto"),ColumnSpacing=10};
        var reset=Make("恢复全部默认",Restore,105);
        reset.IsEnabled=!draft.ReadOnly;
        apply=Make("应用并关闭",ApplyChanges,116,true);
        Put(footer,reset);
        Put(footer,Caption("保留  Ctrl+S、F8、Ctrl+Shift+S",12,Dim),1);
        Put(footer,Make("取消",CloseDialog,74),2);
        Put(footer,apply,3);
        Put(page,footer,0,3);
        Content=page;
        Render(prefs.Notice.Length>0?prefs.Notice:"所有修改在应用后生效。关闭窗口会舍弃草稿。",prefs.Notice.Length>0);
        AddHandler(InputElement.KeyDownEvent,Down,RoutingStrategies.Tunnel,true);
        AddHandler(InputElement.KeyUpEvent,Up,RoutingStrategies.Tunnel,true);
        Deactivated+=(_,_)=>{
            captured.Clear();
            if(recording!=null||pending!=null)Abort();
        };
    }
    static void Put(Grid grid,Control item,int col=0,int row=0){
        Grid.SetColumn(item,col);Grid.SetRow(item,row);grid.Children.Add(item);
    }
    static TextBlock Caption(string text,double size,IBrush color,bool strong=false)=>new(){
        Text=text,Foreground=color,FontSize=size,FontWeight=strong?FontWeight.SemiBold:FontWeight.Normal,
        TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center
    };
    static Button Make(string text,Action command,double width,bool primary=false){
        var b=new Button{Content=text,MinWidth=width,Height=32,Padding=new Thickness(6,2),FontSize=12,
            CornerRadius=new CornerRadius(5),Foreground=primary?Back:White,Background=primary?Mint:Tile,
            BorderBrush=primary?Mint:Stroke,BorderThickness=new Thickness(1),
            HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center};
        b.Click+=(_,_)=>command();
        return b;
    }
    Border Group((string Caption,string[] Actions) section){
        var rows=new StackPanel{Spacing=5};
        rows.Children.Add(Caption(section.Caption,13,Mint,true));
        foreach(var id in section.Actions){
            var row=new Grid{ColumnDefinitions=new("*,145,Auto,Auto"),ColumnSpacing=5};
            var assign=Make("",()=>Listen(id),110);
            assign.HorizontalAlignment=HorizontalAlignment.Stretch;
            var clear=Make("清空",()=>Offer(id,null),44);
            var reset=Make("还原",()=>Offer(id,DeskPrefs.BindingDraft.Default(id)),44);
            assign.IsEnabled=clear.IsEnabled=reset.IsEnabled=!draft.ReadOnly;
            keyButtons.Add(id,assign);
            Put(row,Caption(Labels[id],13,White));Put(row,assign,1);Put(row,clear,2);Put(row,reset,3);
            rows.Children.Add(row);
        }
        return new Border{Background=Surface,BorderBrush=Stroke,BorderThickness=new Thickness(1),
            Padding=new Thickness(11,10),CornerRadius=new CornerRadius(9),Child=rows};
    }
    internal static string Format(Chord? chord){
        if(chord is not {} key)return "未绑定";
        string name=key.Main.Length==2&&key.Main[0]=='D'&&char.IsAsciiDigit(key.Main[1])?key.Main[1..]:key.Main;
        return (key.Ctrl?"Ctrl+":"")+(key.Shift?"Shift+":"")+(key.Alt?"Alt+":"")+name;
    }
    void Render(string text,bool warn=false){
        message.Text=text;message.Foreground=warn?Gold:Dim;
        confirm.IsVisible=pending!=null;stop.IsVisible=recording!=null||pending!=null;
        apply.IsEnabled=!draft.ReadOnly&&draft.Changes>0&&!stop.IsVisible;
        count.Text=draft.ReadOnly?"当前设置只读":draft.Changes>0?$"{draft.Changes} 项待应用":$"{keyButtons.Count} 个动作 · 设置版本 {prefs.Generation}";
        foreach(var (id,b) in keyButtons){
            bool active=recording==id,conflict=pending?.Action==id;
            b.Content=active?"请按下主键…":Format(draft.Keys[id]);
            b.Background=active?Accent:Tile;
            b.Foreground=active?Mint:conflict?Rose:draft.Keys[id]==null?Dim:White;
            b.BorderBrush=active?Mint:conflict?Gold:Stroke;
        }
    }
    void Listen(string id){
        recording=id;pending=null;
        Render("正在录入「"+Labels[id]+"」，请按主键。单独按修饰键不会提交。");
    }
    void Abort(){
        recording=null;pending=null;
        Render("已取消录入，之前的草稿已保留。");
    }
    void Offer(string id,Chord? key){
        recording=null;pending=null;
        if(key is {} value&&draft.Conflict(id,value) is {} other){
            pending=(id,value);
            Render($"{Format(key)} 已绑定「{Labels[other]}」。替换后将清空原动作，改为「{Labels[id]}」。",true);
            return;
        }
        Assign(id,key,false);
    }
    void Accept(){
        if(pending is {} item)Assign(item.Action,item.Key,true);
    }
    void Assign(string id,Chord? chord,bool replace){
        pending=null;recording=null;
        try{
            draft.Assign(id,chord,replace);
            Render($"「{Labels[id]}」已设为 {Format(chord)}，应用后生效。");
        }catch(ChartEditException ex){Render(ex.Message,true);}
    }
    void Restore(){
        recording=null;pending=null;
        try{
            draft.Defaults();
            Render("已将默认键位载入草稿，点击应用后生效。");
        }catch(ChartEditException ex){Render(ex.Message,true);}
    }
    void CloseDialog()=>Close();
    void ApplyChanges(){
        if(stop.IsVisible||draft.Changes==0||draft.ReadOnly)return;
        try{
            int total=draft.Changes;
            draft.Apply();
            Applied=true;ResultText=$"已保存 {total} 项键位设置 · 版本 {prefs.Generation}";
            Close();
        }catch(Exception ex)when(ex is ChartEditException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException){
            Render("未保存，当前键位保持不变。"+ex.Message,true);
        }
    }
    void Down(object? sender,KeyEventArgs e){
        if(captured.Contains(e.Key)){e.Handled=true;return;}
        if(e.Key==Key.Escape){
            e.Handled=true;
            if(recording!=null||pending!=null){captured.Add(e.Key);Abort();}
            else Close();
            return;
        }
        if(recording is not {} id)return;
        e.Handled=true;
        captured.Add(e.Key);
        if(e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)return;
        var m=e.KeyModifiers;
        if((m&~(KeyModifiers.Control|KeyModifiers.Alt|KeyModifiers.Shift))!=0){
            Render("不支持系统修饰键，请重新录入或按 Esc。",true);return;
        }
        // Avalonia aliases Enter/Return and PageUp/Prior. Match DeskKeys.
        string name=e.Key switch{
            Key.Enter=>"Enter",Key.PageUp=>"PageUp",Key.PageDown=>"PageDown",_=>e.Key.ToString()
        };
        Offer(id,new Chord(name,m.HasFlag(KeyModifiers.Control),
            m.HasFlag(KeyModifiers.Shift),m.HasFlag(KeyModifiers.Alt)));
    }
    void Up(object? sender,KeyEventArgs e){
        if(captured.Remove(e.Key))e.Handled=true;
    }
}
