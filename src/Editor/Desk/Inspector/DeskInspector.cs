using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;
namespace AStudio;

// A projection of the active viewport. Keep the controls stable across pointer
// updates. No button holds a note reference or calls an editor directly.
internal sealed partial class DeskInspector : UserControl
{
    static IBrush Ink(string value)=>new SolidColorBrush(Color.Parse(value));
    static readonly IBrush PanelInk=Ink("#152231"),Inset=Ink("#0E1926"),Line=Ink("#314457"),
        Tile=Ink("#223448"),Active=Ink("#174845"),TextInk=Ink("#EEF5FF"),Soft=Ink("#ACBED2"),
        Mint=Ink("#68E4CE"),Gold=Ink("#FFD080"),Rose=Ink("#FF969D"),Violet=Ink("#CCB9FF");
    static readonly (Variant Kind,string Label,string Description)[] Flicks=[
        (Variant.FlickAuto,"A  自动","自动"),(Variant.FlickLeft,"L  左","向左"),(Variant.FlickRight,"R  右","向右")];
    static readonly (Variant Kind,string Label,string Description)[] Extras=[
        (Variant.ExUp,"U","上"),(Variant.ExDown,"D","下"),(Variant.ExLeft,"L","左"),(Variant.ExRight,"R","右"),
        (Variant.ExCentre,"C","中心"),(Variant.ExRotateLeft,"RL","左旋"),
        (Variant.ExRotateRight,"RR","右旋"),(Variant.ExInOut,"IO","由内向外")];
    static readonly Dictionary<string,string> Routes=new(){
        ["left"]="nudge.left",["right"]="nudge.right",["mirror"]="selection.mirror",
        ["delete"]="selection.delete",["undo"]="history.undo",["redo"]="history.redo",["clear"]="selection.clear"
    };
    readonly DeskSession session;
    readonly Action<string> invoke;
    readonly ShortcutTips shortcuts=new();
    readonly Dictionary<string,Button> buttons=new();
    readonly Dictionary<string,Request> requests=new();
    readonly TextBlock title=Caption("选区属性",15,TextInk,true),description=Caption("",14,Mint,true),
        position=Caption(),source=Caption("",11),notice=Caption("",12),history=Caption("",11),
        direction=Caption("方向",13,TextInk,true),span=Caption("",12,Mint,true),
        tip=Caption("",12),tool=Caption("",12,Soft),mode=Caption("",11,Mint,true);
    readonly StackPanel flickPanel=new(){Spacing=4},exPanel=new(){Spacing=4};
    readonly StackPanel directions=new(){Spacing=6};
    readonly StackPanel filters=new(){Spacing=4};
    readonly Grid nativeFilters;
    static readonly (string Id,string Label,int Type)[] Families=[
        ("filter:ex","ExTAP",2),("filter:flick","FLICK",3),("filter:damage","DMG",4),
        ("filter:tap","TAP",1),("filter:air","AIR UC",7)];
    InputRouter? shown;
    RevisionKey? revision;
    ImmutableArray<int> selected=[];
    Frame? displayedFrame;
    Availability? displayedReady;
    bool displayedCapture;
    bool displayedUnsaved,displayedFault;
    Variant displayedBrush;
    int displayedWidth,displayedDivisions;
    Phrase? seenClip;
    RepeatDraft? displayedDraft;
    readonly TextBlock clipHint=Caption("",11,Mint);

    static TextBlock Caption(string text="",double size=12,IBrush? color=null,bool strong=false)=>new(){
        Text=text,FontSize=size,Foreground=color??Soft,TextWrapping=TextWrapping.Wrap,
        FontWeight=strong?FontWeight.SemiBold:FontWeight.Normal,VerticalAlignment=VerticalAlignment.Center
    };
    static Border Rule()=>new(){Background=Line,Height=1,Margin=new Thickness(0,3)};
    static Grid Split(Avalonia.Controls.Control first,Avalonia.Controls.Control second){
        var grid=new Grid{ColumnDefinitions=new("*,Auto")};
        grid.Children.Add(first);
        Grid.SetColumn(second,1);grid.Children.Add(second);
        return grid;
    }
    static Grid Row(params Button[] elements){
        var grid=new Grid{ColumnDefinitions=new(string.Join(",5,",Enumerable.Repeat("*",elements.Length)))};
        for(int i=0;i<elements.Length;i++){
            Grid.SetColumn(elements[i],i*2);grid.Children.Add(elements[i]);
        }
        return grid;
    }
    Button Make(string id,string label,string help,Request? request=null){
        var b=new Button{
            Content=label,Tag=id,Background=Tile,BorderBrush=Line,BorderThickness=new Thickness(1),
            Foreground=id=="delete"?Rose:TextInk,FontSize=12,Padding=new Thickness(3,3),
            MinWidth=0,MinHeight=28,CornerRadius=new CornerRadius(5),
            HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center,
            VerticalContentAlignment=VerticalAlignment.Center
        };
        if(request!=null)requests.Add(id,request);
        buttons.Add(id,b);shortcuts.Register(b,id,help);
        b.Click+=(_,_)=>{
            var router=session.Router;
            if(b.IsEnabled&&ReferenceEquals(shown,router)&&session.Doc.View.Key==revision&&
               router.Control.Selection==selected&&!router.Captured&&router.Control.Preview.IsEmpty)
                invoke(id);
            else RefreshState();
        };
        return b;
    }
    Button Rotate((Variant Kind,string Label,string Description) option)=>
        Make("turn:"+option.Kind,option.Label,"将所选短键改为"+option.Description,new(EditKind.Turn,Kind:option.Kind));
    static string WidthId(int value)=>"width:"+value.ToString(CultureInfo.InvariantCulture);
    internal DeskInspector(DeskSession session,Action<string> invoke){
        this.session=session;this.invoke=invoke;
        var stack=new StackPanel{Margin=new Thickness(12,12),Spacing=7};
        var card=new StackPanel{Spacing=4,Children={description,position,source,notice}};
        var clear=Make("clear","取消选择","清空选区，保留谱面物件");
        clear.Padding=new Thickness(7,2);clear.FontSize=11;
        stack.Children.Add(Split(title,clear));
        stack.Children.Add(new Border{Child=card,Background=Inset,BorderBrush=Line,BorderThickness=new Thickness(1),
            Padding=new Thickness(9,8),CornerRadius=new CornerRadius(7)});
        stack.Children.Add(Make("editable","仅选可编辑项","明确移除选区内的只读对象，谱面保持不变"));
        filters.Children.Add(Caption("仅保留选区内的短键",11,Mint,true));
        var familyButtons=Families.Select(f=>{
            var button=Make(f.Id,f.Label,"选区中仅保留 "+(f.Type==4?"DAMAGE":f.Label)+" 短键，排除只读对象。谱面不变。");
            button.FontSize=11;
            return button;
        }).ToArray();
        filters.Children.Add(Row(familyButtons[..3]));
        nativeFilters=Row(familyButtons[3..]);
        filters.Children.Add(nativeFilters);
        stack.Children.Add(filters);
        stack.Children.Add(Row(
            Make("pattern","节拍重复…","选中短键后按当前网格预览多组副本，可逐组横移轨道。原选区保留在原处。"),
            Make("pattern-align","网格对齐…","逐拍吸附或整组平移，原有宽度、轨道和方向不改变。")));
        stack.Children.Add(Row(
            Make("pattern-freeze","暂存片段","暂存选中的短键。切换谱面后仍可用，关窗后清空。"),
            Make("pattern-stamp","放置片段…","按原位置或右键定下的起点预览，不依赖当前选区。")));
        stack.Children.Add(Make("pattern-space","同拍排布…","同一拍的地面与 AIR 分层排布，每层至少两枚，单键不动。预览靠左、居中、靠右、铺满或两端固定。只修改起轨。"));
        stack.Children.Add(Make("pattern-directions","还原片段方向…","第 2 步，按暂存片段预览改向。只影响刚按基础 A/U 放置的短键，另行确认后才应用。"));
        stack.Children.Add(clipHint);
        flickPanel.Children.Add(Row(Flicks.Select(Rotate).ToArray()));
        foreach(var line in Extras.Chunk(4))exPanel.Children.Add(Row(line.Select(Rotate).ToArray()));
        directions.Children.Add(direction);directions.Children.Add(flickPanel);directions.Children.Add(exPanel);
        stack.Children.Add(directions);
        stack.Children.Add(Split(Caption("选区宽度",13,TextInk,true),span));
        var widths=new StackPanel{Spacing=4};
        foreach(var line in Enumerable.Range(1,16).Chunk(4))
            widths.Children.Add(Row(line.Select(w=>Make(WidthId(w),w.ToString(CultureInfo.InvariantCulture),
                $"将所选短键的宽度改为 {w} 轨",new(EditKind.Width,Width:w))).ToArray()));
        stack.Children.Add(widths);
        stack.Children.Add(Row(Make("left","← 左移","向左移动一轨"),Make("right","右移 →","向右移动一轨")));
        stack.Children.Add(Row(Make("mirror","左右镜像","沿十六轨中线镜像，左右方向一同翻转"),
            Make("delete","删除","删除所选独立短键，可按组撤销")));
        stack.Children.Add(Rule());
        stack.Children.Add(Split(Caption("命令历史",13,TextInk,true),mode));
        stack.Children.Add(Row(Make("undo","撤销","撤销一组命令"),Make("redo","重做","重做一组命令")));
        stack.Children.Add(MakeGuide(true));stack.Children.Add(MakeGuide(false));
        stack.Children.Add(history);
        stack.Children.Add(Rule());
        stack.Children.Add(tool);stack.Children.Add(tip);
        Content=new Border{
            Background=PanelInk,BorderBrush=Line,BorderThickness=new Thickness(1,0,0,0),
            Child=new ScrollViewer{
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=stack
            }
        };
        RefreshState();
    }

    static string NameOf(Variant kind)=>kind switch{
        Variant.Damage=>"DAMAGE",Variant.Flick=>"FLICK  N",
        Variant.Tap=>"TAP",Variant.AirUC=>"AIR UC",
        Variant.FlickAuto=>"FLICK  A",Variant.FlickLeft=>"FLICK  L",Variant.FlickRight=>"FLICK  R",
        _=>"ExTAP  "+Extras.FirstOrDefault(x=>x.Kind==kind).Label
    };
    void Highlight(string id,bool active){
        var b=buttons[id];
        b.Background=active?Active:Tile;b.BorderBrush=active?Mint:Line;
        b.Foreground=active?Mint:TextInk;
    }
    internal Button HistoryButton(string id)=>buttons[id];
    internal bool AllowsQuick(string id)=>buttons.TryGetValue(id,out var b)&&b.IsEnabled;
    internal void RefreshState(){
        shortcuts.Update(session.Router);
        var router=session.Router;
        var ui=router.Control;
        var frame=session.Doc.View;
        var ids=ui.Selection;
        if(session.Doc.View.Key!=frame.Key||ids.Any(i=>(uint)i>=(uint)frame.Items.Length)){
            shown=null;
            foreach(var b in buttons.Values)b.IsEnabled=false;
            notice.Text="谱面已改变，请重新选取";notice.IsVisible=true;
            return;
        }
        bool capturing=router.Captured||!ui.Preview.IsEmpty;
        bool unsaved=session.HasUnsaved;
        var ready=router.Status(frame.Key,"selection.clear");
        var look=session.Viewing;
        // Hover may update the canvas several times per frame. Do not rebuild
        // all candidate width and direction groups when only the cursor moved.
        if(ReferenceEquals(shown,router)&&ReferenceEquals(displayedFrame,frame)&&selected==ids&&
           displayedReady==ready&&displayedCapture==capturing&&displayedUnsaved==unsaved&&displayedFault==session.StorageFault&&
           displayedBrush==session.Kind&&displayedWidth==session.Width&&displayedDivisions==session.Divisions&&
           ReferenceEquals(seenClip,session.Clip)&&ReferenceEquals(displayedLook,look)&&ReferenceEquals(displayedDraft,ui.Pattern))return;
        displayedDraft=ui.Pattern;
        shown=router;revision=frame.Key;selected=ids;
        displayedFrame=frame;displayedReady=ready;displayedCapture=capturing;
        displayedUnsaved=unsaved;displayedFault=session.StorageFault;
        displayedBrush=session.Kind;displayedWidth=session.Width;displayedDivisions=session.Divisions;
        var items=ids.Select(i=>frame.Items[i]).ToArray();
        var first=items.FirstOrDefault();
        var locked=items.FirstOrDefault(n=>n.Reference==null);
        var mixed=locked!=null&&items.Any(n=>n.Reference!=null);
        bool any=first!=null,free=any&&locked==null;
        bool hasN=items.Any(n=>n.Reference?.Short.Kind==Variant.Flick);
        bool ex=free&&items.All(n=>n.Reference?.Short.Type==2);
        bool fl=free&&!hasN&&items.All(n=>n.Reference?.Short.Type==3);
        bool idle=!capturing&&ready.Enabled;
        Guides(frame,idle,look);
        bool historyReady=idle;
        idle=idle&&look==null;
        buttons["pattern"].IsEnabled=idle&&free&&!hasN&&Controller.HasTemplate(frame);
        buttons["pattern-align"].IsEnabled=idle&&free&&!hasN&&session.Divisions!=0;
        buttons["pattern-space"].IsEnabled=idle&&free&&ids.Length is >=2 and <=512&&items.GroupBy(n=>n.Tick).Any(g=>g.Skip(1).Any());
        seenClip=session.Clip;
        var turn=buttons["pattern-directions"];
        int pending=session.DirectionCount;
        turn.IsVisible=pending>0;
        turn.IsEnabled=pending>0&&idle&&displayedDraft==null;
        turn.Content=$"还原片段方向…  {pending} 枚";
        turn.Foreground=Mint;turn.BorderBrush=Mint;
        buttons["pattern-freeze"].IsEnabled=idle&&free&&!hasN&&ids.Length<=512;
        bool restrictedClip=!frame.NativeLayers&&seenClip?.Notes.Any(n=>n.IsNative)==true;
        buttons["pattern-stamp"].IsEnabled=idle&&!restrictedClip&&seenClip!=null&&Controller.HasTemplate(frame);
        clipHint.Text=seenClip is {} p?$"{p.Track} · r{p.Revision} · {p.Notes.Length} 枚　原点 {p.First} / X {p.Left}":"跨谱暂存不占用系统剪贴板";
        if(restrictedClip)clipHint.Text+=" · 此稿不能放置含 TAP 或 AIR UC 的片段。";
        bool commonWidth=first!=null&&items.All(n=>n.Width==first.Width);
        var chosen=first?.Reference?.Short.Kind;
        bool same=chosen!=null&&items.All(n=>n.Reference?.Short.Kind==chosen);
        title.Text=ids.Length>1?$"已选 {ids.Length} 项":"选区属性";
        description.Text=first==null?"尚未选择物件":
            $"{(chosen is {} k?NameOf(k):DeskPaint.ProtectedName(first.Kind))}   #{first.Index}";
        description.Foreground=locked!=null?Rose:chosen==Variant.Tap?Rose:ex?Gold:fl||hasN?Violet:Mint;
        position.Text=first==null?"点选或框选。Shift 追加，Ctrl 点选切换，Ctrl 框选扣除。":
            $"{(ids.Length>1?"锚点  ":"")}Tick {first.Tick}   X {first.X}   宽 {first.Width}";
        source.Text=first?.Location??"";source.IsVisible=any;
        notice.Foreground=locked!=null?Rose:Gold;
        notice.Text=locked!=null?$"#{locked.Index} 只读 · {locked.Block??"受保护的记录"}":
            capturing?"预览中，松开提交或按 Esc 取消。":
            hasN?"存量 FLICK N 仅可横移或删除。":!ready.Enabled?ready.Reason:"";
        notice.IsVisible=!string.IsNullOrEmpty(notice.Text);
        var editable=buttons["editable"];
        editable.IsVisible=mixed;editable.IsEnabled=mixed&&idle;
        filters.IsVisible=false;
        nativeFilters.IsVisible=items.Any(n=>n.Reference?.Short.IsNative==true);
        foreach(var (id,label,type) in Families){
            int count=items.Count(n=>n.Reference?.Short.Type==type);
            bool available=count>0&&count<ids.Length;
            filters.IsVisible|=available;
            buttons[id].IsEnabled=available&&idle;
            buttons[id].Content=count<1000?$"{label} {count}":$"{label} 999+";
        }
        buttons["clear"].IsVisible=any;
        foreach(var pair in Routes){
            bool historyCommand=pair.Key=="undo"||pair.Key=="redo";
            buttons[pair.Key].IsEnabled=(historyCommand?historyReady:idle)&&(historyCommand||any)&&router.Status(frame.Key,pair.Value).Enabled;
        }
        buttons["undo"].Content=$"撤销  {frame.UndoCount}";
        buttons["redo"].Content=$"重做  {frame.RedoCount}";
        mode.Text=session.StorageFault?"存档异常":unsaved?"未保存":"已同步";
        mode.Foreground=session.StorageFault?Rose:unsaved?Gold:Mint;
        history.Text=$"修订 {frame.Key.Revision}  ·  {frame.Items.Length} 条记录";
        directions.IsVisible=fl||ex;flickPanel.IsVisible=fl;exPanel.IsVisible=ex;
        direction.Text=fl?"FLICK 方向":"ExTAP 方向";
        span.Text=commonWidth?$"{first!.Width} 轨":any?"多种宽度":"未选择";
        foreach(var (id,request) in requests){
            bool isWidth=request.Action==EditKind.Width;
            bool possible=isWidth?free&&!hasN:fl?request.Kind is Variant.FlickAuto or Variant.FlickLeft or Variant.FlickRight:
                ex&&Extras.Any(option=>option.Kind==request.Kind);
            bool current=isWidth?commonWidth&&first?.Width==request.Width:same&&chosen==request.Kind;
            Highlight(id,current);
            buttons[id].IsEnabled=idle&&possible&&!current&&ui.Can(frame.Key,request).Enabled;
        }
        tool.Text=$"笔刷  {NameOf(session.Kind)}  ·  {session.Width} 轨"+(session.BrushUnavailable?" · 此稿不可用":"");
        tip.Text=mixed?"只读对象会阻止整组编辑。可先选取可编辑项，再操作。":
            session.BrushUnavailable?"此稿只支持 ExTAP、FLICK 和 DAMAGE 笔刷。":
            !Controller.HasTemplate(frame)?"当前文本缺少有效的追加模板，暂时不能放置或粘贴。":
            items.Any(n=>n.Reference?.Short.IsNative==true)?
                "地面与 AIR 可叠放。用 Ctrl + 右键打开参数卡，点「查看下一枚」换层。":
            hasN?"镜像只会改变 N 的起轨，方向始终保留 N。":
            fl?"L 和 R 从 A 改向。选中的短键须同属 FLICK。":
            ex?"RL 左旋，RR 右旋，IO 由内向外。旧 OI 保持只读。":
            "先放置 FLICK A，选中后可改为 L 或 R。";
    }
}
