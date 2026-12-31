using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
namespace AStudio;

internal sealed partial class DesktopWindow {
    readonly TextBox locationText=new(){
        Width=140,MinWidth=0,MinHeight=28,Height=29,FontSize=12,
        Watermark="tick 或 tick@轨道",Padding=new Thickness(7,2),
        VerticalContentAlignment=VerticalAlignment.Center
    };
    static readonly string[] locationLabels=["全部","可编辑","多押","混合键","FLICK","ExTAP","DAMAGE","只读","TAP","AIR UC"];
    readonly ComboBox locationFilter=new(){
        ItemsSource=locationLabels,SelectedIndex=2,MinWidth=0,Width=100,FontSize=12,
        MinHeight=28,Height=29,VerticalContentAlignment=VerticalAlignment.Center
    };
    Control LocationBar(){
        var row=Row(5);
        ToolTip.SetTip(locationText,"精确跳转到 24120，或输入 24120@05 同时锁定 X 05。粘贴时最早时刻和最左轨精确对齐，不再吸附。+120 和 -120 按上次定位平移（使用英文加减号）。");
        ToolTip.SetTip(locationFilter,"筛选上一处、下一处和末处。多押与键种筛选只统计可编辑音符，混合键需至少两类。");
        locationText.KeyDown+=(_,e)=>{
            if(!keys.Composing&&e.Key==Key.Enter&&e.KeyModifiers==KeyModifiers.None){
                e.Handled=true;InvokeAction("locate-go");
            }
        };
        void Add(string id,string label,string tip){
            var b=Make("locate-"+id,label,tip);b.Height=28;b.Padding=new Thickness(8,1);
            row.Children.Add(b);
        }
        row.Children.Add(locationText);Add("go","定位","按输入的精确 tick 跳转，回车也可以");
        row.Children.Add(Rule());row.Children.Add(locationFilter);
        Add("prev","上一处","严格早于定位点，越过首处循环至末处");
        Add("next","下一处","严格晚于定位点，越过末处循环至首处");
        Add("last","末处","当前筛选的最晚 tick");
        row.Children.Add(Rule());
        Add("chord","选同拍","选取定位点的全部物件，包括只读行。需要时再点「仅选可编辑项」");
        Add("detail","细看","放大定位点或预览端点。再点还原，回到细看前的视野");
        return WithAnchorHint(row);
    }
    void Locate(string id){
        if(session.Router.Captured||!session.Router.Control.Preview.IsEmpty)
            throw new ChartEditException("CAPTURE","请先完成上一次手势");
        var key=displayed;
        if(key!=session.Doc.View.Key)throw new ChartEditException("STALE","谱面改变，请重新定位");
        if(id=="locate-detail"){Detail(key);return;}
        var current=session.NavigationTick;
        if(id=="locate-chord"){
            if(session.EnteringPoint)throw new ChartEditException("ORIGIN",BlankCommand||locationIO.NeedsInput?EntryHelp:"请先按回车定位。");
            bool fromGuide=session.Viewing!=null;
            if(current==null)throw new ChartEditException("ORIGIN","请先定位一个 tick");
            int count=session.SelectAtLocation(key,current.Value);
            if(fromGuide)session.UseGuideTick(current.Value);
            ClosePattern();canvas.Focus();
            int blocked=session.Router.Control.Blocked.Length;
            session.LocatedAt(current.Value);
            session.Notify($"已选择 tick {current} 的 {count} 枚物件"+(blocked==0?"":$"，其中 {blocked} 枚只读"));
            return;
        }
        if(id=="locate-go"){
            var point=ReadCommand(current);
            canvas.Focus();canvas.Jump(point.Tick,point.Lane,true);
            return;
        }
        int filter=locationFilter.SelectedIndex;
        if((uint)filter>=(uint)locationLabels.Length)throw new InvalidOperationException("请选择定位条件");
        Traverse step=id switch{
            "locate-prev"=>Traverse.Previous,"locate-next"=>Traverse.Next,"locate-last"=>Traverse.Last,
            _=>throw new InvalidOperationException("未知定位指令")
        };
        var result=session.Index().Find(key,(LocateKind)filter,step,current??(long)session.Origin);
        canvas.Focus();canvas.Jump(result.Tick);
        session.Notify($"{locationLabels[filter]}　{result.Ordinal} / {result.Total}　·　tick {result.Tick}"+
            (result.Wrapped?"　·　已循环":""));
    }
}
