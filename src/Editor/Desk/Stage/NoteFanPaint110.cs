using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // Keep the controls beside the numbers so they never cover the note.
    void InspectorTools110(StackPanel stack,CoordEdit110 item,TextBlock caption,Func<bool> current){
        if(item.Locked||item.Input!=null)return;
        var path=item.Path;
        Button Command(string id,string label,bool selected=false){
            var b=PanelKey108(label,selected);
            b.Name="note_"+id;
            b.HorizontalAlignment=HorizontalAlignment.Stretch;
            b.Padding=new Thickness(3,1);b.FontSize=13;
            b.Click+=(_,_)=>{if(current())InspectorCommand110(id);};
            return b;
        }
        void Row(params Control[] buttons){
            if(buttons.Length!=0)stack.Children.Add(FillRow108(string.Join(",",buttons.Select(_=>"*")),buttons));
        }
        if(item.Action!=null){
            Row(Command("owner","线段"),Command("toggle","移除 Action"));
            return;
        }
        if(ExCheck110(item,caption,current) is {} box)stack.Children.Add(box);
        if(path==null)return;
        PointControlsR5(stack,item,current);
        if(ArrowGlyph.Valid(path.Pen)){
            Row(Command("arrow3",ArrowGlyph.Rise(path.Pen)?"转 Down":"转 Up"),Command("arrow4","接 Hold"),Command("arrow5","接 Slide"));
            return;
        }
        if(path.Pen=="slide"){Row(Command("extend","续画"));return;}
        if(path.Pen is not ("line" or "airhold" or "crush"))return;
        if(path.Nodes.Length<2){
            if(path.Pen=="crush")Row(Command("extend","续画"));
            return;
        }
        var tools=new StackPanel{Spacing=6};
        stack.Children.Add(tools);
        void Update(){
            if(!current()||coords110 is not {Path:{} owner} live)return;
            var spot=InspectorSpot110(live);
            var actions=new List<Control>();
            if(owner.Pen is "line" or "crush"){
                if(spot.Node||SkyChange109.Between(owner,spot.End,spot.Tick))
                    actions.Add(Command("point",spot.Node?"改 X / Z":"插入节点"));
                if(owner.Pen=="crush"){
                    if(!spot.Node&&SkyChange109.Between(owner,spot.End,spot.Tick))actions.Add(Command("split","沿线插点"));
                    else if(spot.Node&&SkyChange109.CanDrop(owner,spot.Index))actions.Add(Command("drop","移除节点"));
                }
            }
            if(owner.Pen is "line" or "airhold"&&spot.Tick>owner.First)
                actions.Add(Command("toggle",spot.ContainsHit?"移除 Action":"添加 Action"));
            if(owner.Pen=="airhold"){
                actions.Add(Command("batch","补齐 Action"));
                actions.Add(Command("switch","转 Slide"));
            }else actions.Add(Command("extend","续画"));
            bool stack=owner.Pen=="line"&&spot.Tick>owner.First&&spot.Node&&
                (!CornerR5.LastAt(owner.Nodes,spot.Index)||spot.Index>0&&owner.Nodes[spot.Index-1].Tick==spot.Tick);
            string text="选中位置   "+AirUnits110.Clock(spot.Tick)+" t"+(stack?"   ·   Action 跟随同拍末点":"");
            if(owner.Pen=="crush"&&!spot.Node&&SkyChange109.Between(owner,spot.End,spot.Tick)){
                var point=SplitPoint813(spot);
                text=$"{spot.Tick} t  ·  插点 {BrushX813(point.AxisX)}  Z {AirUnits110.Number(point.HeightZ)}  宽 {point.Width}";
            }
            var hint=Label(text,12);
            hint.Foreground=SkySoft109;
            tools.Children.Clear();tools.Children.Add(hint);
            tools.Children.Add(FillRow108(string.Join(",",actions.Select(_=>"*")),actions.ToArray()));
        }
        Update();
        refreshToolsR5=Update;
    }
}
