using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;
namespace AStudio;

internal sealed partial class DesktopWindow {
    // Both endpoints remain provisional until the entire transaction succeeds.
    sealed record FillStart108(RevisionKey Key,int Serial,Shape First,double Axis);
    FillStart108? fillStart108;
    Shape? fillEnd108,fillAim108;
    Shape[] fillNotes108=[];
    double fillEndAxis93;
    int fillKind108;
    bool buildingFill108;
    static readonly Variant[] fillIds108=[Variant.Tap,Variant.ExUp,Variant.FlickAuto];
    readonly Border fillCover108=new(){IsVisible=false,Background=Brush("#2D040912")};
    readonly Border fillCard108=new(){Width=406,Background=Brush("#FC122131"),BorderBrush=Brush("#496079"),
        BorderThickness=new Thickness(1),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right,
        CornerRadius=new CornerRadius(12),Padding=new Thickness(20,18),Margin=new Thickness(16)};
    readonly TextBlock fillCount108=Label("",15),fillInfo108=Label("",12);
    readonly Button fillOk108=PanelKey108("确定填充",true),fillCancel108=PanelKey108("取消"),
        fillLess108=PanelKey108("−"),fillMore108=PanelKey108("+");
    readonly Button[] fillCurves108=new Button[4],fillWidthCurves93=new Button[4],fillKinds108=new Button[3];
    readonly TextBox fillStartWidth93=AxisEntry108("起点键宽","1–16"),fillEndWidth93=AxisEntry108("终点键宽","1–16");
    readonly ComboBox fillCenter93=new(){Name="fillCenter93"},fillWidth93=new(){Name="fillWidth93"};
    readonly TextBox fillDensity108=AxisEntry108("填充节拍密度","每拍格数");
    readonly FillChart108 fillChart108=new(){Height=116,ClipToBounds=true};
    sealed class FillChart108:Control {
        internal Shape[] Notes=[];
        static readonly Pen sky=new(Brush("#33607991"),.8),center=new(Brush("#5F7B99"),1),
            stroke=new(Brush("#BB6CEADA"),1.5),edge=new(Brush("#6277BACB"),1);
        static readonly IBrush red=Brush("#FF7676"),amber=Brush("#FFD158"),cyan=Brush("#4AE4EC"),
            white=Brush("#F0FCFF"),back=Brush("#091421");
        public override void Render(DrawingContext dc){
            base.Render(dc);
            double w=Bounds.Width,h=Bounds.Height;
            dc.DrawRectangle(back,null,new Rect(Bounds.Size),6,6);
            if(w<40||h<32)return;
            double unit=(w-24)/16;
            for(int i=0;i<=16;i++){
                double x=12+i*unit;dc.DrawLine(i%4==0?center:sky,new Point(x,8),new Point(x,h-8));
            }
            if(Notes.Length<2)return;
            var first=Notes[0];var last=Notes[^1];
            double pos(double x)=>12+x*unit;
            double top(double t)=>h-13-(h-26)*t;
            // Connect snapped positions so width changes and edge clamping
            // in the mini preview exactly match the notes on the road.
            double Y(Shape n)=>top((n.Tick-first.Tick)/(double)(last.Tick-first.Tick));
            for(int i=1;i<Notes.Length;i++){
                var a=Notes[i-1];var b=Notes[i];
                double u=Y(a),v=Y(b);
                dc.DrawLine(edge,new(pos(a.X),u),new(pos(b.X),v));
                dc.DrawLine(edge,new(pos(a.X+a.Width),u),new(pos(b.X+b.Width),v));
                dc.DrawLine(stroke,new(pos(a.X+a.Width*.5),u),new(pos(b.X+b.Width*.5),v));
            }
            double dh=Math.Clamp((h-26)/(Notes.Length-1)*.58,1.2,6);
            for(int i=0;i<Notes.Length;i++){
                var n=Notes[i];
                double left=pos(n.X)+1,length=unit*n.Width-2,y=Y(n);
                var ink=n.Kind==Variant.ExUp?amber:n.Kind==Variant.FlickAuto?cyan:red;
                bool end=i==0||i==Notes.Length-1;
                double a=end?7:dh;
                dc.DrawRectangle(ink,end?new Pen(white,1.2):null,new Rect(left,y-a*.5,length,a),2,2);
            }
        }
    }

    static Grid FillRow108(string columns,params Control[] cells){
        var row=new Grid{ColumnDefinitions=new ColumnDefinitions(columns)};
        for(int i=0;i<cells.Length;i++){Grid.SetColumn(cells[i],i);row.Children.Add(cells[i]);}
        return row;
    }
    static TextBlock FillCaption108(string text){
        var label=Label(text,13);
        label.Foreground=Soft;label.VerticalAlignment=VerticalAlignment.Center;
        return label;
    }
    static void FillNumber93(TextBox field){
        field.TextAlignment=TextAlignment.Center;field.FontWeight=FontWeight.SemiBold;
        field.Foreground=Mint;field.Margin=new Thickness(4,0);field.MaxLength=8;
        field.MinWidth=0;field.MinHeight=32;field.Height=32;field.Padding=new Thickness(3,2);
    }
    Grid FillWidthEditor93(string title,TextBox field){
        FillNumber93(field);
        var lower=PanelKey108("−");var higher=PanelKey108("+");
        foreach(var b in new[]{lower,higher}){
            b.Width=29;b.Height=32;b.Padding=new Thickness(1);
            Avalonia.Automation.AutomationProperties.SetName(b,(b==lower?"减小":"增加")+title);
        }
        bool Read(out int n)=>int.TryParse(field.Text,NumberStyles.None,CultureInfo.InvariantCulture,out n);
        int Limit()=>Math.Max(1,road.FloorMax93-road.FloorMin93);
        void Change(int step){
            int n=Read(out var x)&&x<=16?x:fillStart108?.First.Width??1;
            field.Text=Math.Clamp(n+step,1,Limit()).ToString(CultureInfo.InvariantCulture);
        }
        lower.Click+=(_,_)=>Change(-1);higher.Click+=(_,_)=>Change(1);
        void RefreshButtons(){
            bool valid=Read(out int n)&&n>=1&&n<=Limit();
            lower.IsEnabled=!valid||n>1;higher.IsEnabled=!valid||n<Limit();
        }
        field.PropertyChanged+=(_,e)=>{
            if(e.Property!=TextBox.TextProperty)return;
            RefreshButtons();
            if(!buildingFill108&&fillCover108.IsVisible)UpdateFill108();
        };
        fillCover108.PropertyChanged+=(_,e)=>{
            if(e.Property==Visual.IsVisibleProperty&&fillCover108.IsVisible)RefreshButtons();
        };
        return FillRow108("*,Auto,52,Auto",FillCaption108(title),lower,field,higher);
    }
    static int FillCurve93(ComboBox picker){
        var order=PenCurve.Menu813("slide").Order;
        return (uint)picker.SelectedIndex<(uint)order.Length?order[picker.SelectedIndex]:-1;
    }
    Grid FillEasing93(string title,ComboBox picker,Button[] shortcuts){
        var (order,names)=PenCurve.Menu813("slide");
        picker.ItemsSource=names;picker.HorizontalAlignment=HorizontalAlignment.Stretch;
        picker.MinHeight=32;picker.Height=32;picker.MaxDropDownHeight=236;
        picker.FontSize=13;picker.Padding=new Thickness(7,2);
        Avalonia.Automation.AutomationProperties.SetName(picker,title+"缓动");
        ToolTip.SetTip(picker,"展开选择全部缓动。本次填充不改变轮盘记忆。");
        picker.SelectionChanged+=(_,_)=>{
            if(!buildingFill108&&fillCover108.IsVisible)UpdateFill108();
        };
        var quick=new StackPanel{Orientation=Orientation.Horizontal,Spacing=3,Margin=new Thickness(0,0,8,0)};
        string[] tips=["匀速","先快后慢","先慢后快","平滑"];
        for(int i=0;i<shortcuts.Length;i++){
            int choice=i;
            var button=shortcuts[i]=PanelKey108(PenCurve.Names[i]);
            button.Height=32;button.Width=32;button.Padding=new Thickness(1);
            Avalonia.Automation.AutomationProperties.SetName(button,title+" "+tips[i]);
            ToolTip.SetTip(button,tips[i]);
            button.Click+=(_,_)=>picker.SelectedIndex=Array.IndexOf(order,choice);
            quick.Children.Add(button);
        }
        return FillRow108("63,Auto,*",FillCaption108(title),quick,picker);
    }
    Grid FillKinds93(){
        var row=new Grid{ColumnDefinitions=new ColumnDefinitions("*,*,*")};
        string[] names=["Tap","EX Tap","Flick"];
        for(int i=0;i<names.Length;i++){
            int choice=i;
            var b=fillKinds108[i]=PanelKey108(names[i]);
            b.HorizontalAlignment=HorizontalAlignment.Stretch;
            b.Margin=new Thickness(i==0?0:3,0,i==names.Length-1?0:3,0);
            b.Height=33;b.Click+=(_,_)=>{fillKind108=choice;UpdateFill108();};
            Grid.SetColumn(b,i);row.Children.Add(b);
        }
        return row;
    }
    void AddFill108(Grid view){
        var col=new StackPanel{Spacing=10};
        var heading=Label("缓动填充",20);
        heading.FontWeight=FontWeight.SemiBold;heading.Foreground=Text;
        fillCount108.HorizontalAlignment=HorizontalAlignment.Right;fillCount108.VerticalAlignment=VerticalAlignment.Center;
        fillCount108.FontWeight=FontWeight.SemiBold;fillCount108.Foreground=Mint;
        col.Children.Add(FillRow108("*,Auto",heading,fillCount108));
        fillInfo108.TextWrapping=TextWrapping.Wrap;fillInfo108.Margin=new Thickness(0,-5,0,0);
        col.Children.Add(fillInfo108);
        col.Children.Add(fillChart108);
        col.Children.Add(FillRow108("*,20,*",FillWidthEditor93("起点键宽",fillStartWidth93),
            new Border(),FillWidthEditor93("终点键宽",fillEndWidth93)));
        col.Children.Add(FillEasing93("中心 X",fillCenter93,fillCurves108));
        col.Children.Add(FillEasing93("键宽",fillWidth93,fillWidthCurves93));
        FillNumber93(fillDensity108);
        fillLess108.Width=35;fillMore108.Width=35;fillLess108.Height=fillMore108.Height=32;
        fillLess108.Padding=fillMore108.Padding=new Thickness(2);
        var unit=FillCaption108("格 / 拍");unit.Margin=new Thickness(10,0,0,0);
        col.Children.Add(FillRow108("*,Auto,95,Auto,Auto",FillCaption108("节拍密度"),fillLess108,fillDensity108,fillMore108,unit));
        col.Children.Add(FillRow108("63,*",FillCaption108("音符"),FillKinds93()));
        var end=FillRow108("*,Auto,Auto",FillCaption108(""),fillCancel108,fillOk108);
        end.Margin=new Thickness(0,6,0,0);
        fillOk108.Margin=new Thickness(8,0,0,0);fillOk108.Width=111;fillCancel108.Width=72;
        fillOk108.Height=fillCancel108.Height=34;
        col.Children.Add(end);
        fillCard108.Child=new ScrollViewer{Content=col,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        fillCover108.Child=fillCard108;
        Grid.SetRowSpan(fillCover108,5);fillCover108.ZIndex=52;view.Children.Add(fillCover108);
        KeyboardNavigation.SetTabNavigation(fillCover108,KeyboardNavigationMode.Cycle);
        fillCover108.AddHandler(KeyDownEvent,(_,e)=>{
            if(fillCenter93.IsDropDownOpen||fillWidth93.IsDropDownOpen)return;
            if(e.Key==Key.Escape){e.Handled=true;CloseFill108(false);}
            // Enter on a focused button or picker belongs to that control.
            if(e.Key==Key.Enter&&e.Source is TextBox){e.Handled=true;CloseFill108(true);}
        },RoutingStrategies.Tunnel);
        fillCover108.PointerPressed+=(_,e)=>{
            if(e.Source==fillCover108){e.Handled=true;CloseFill108(false);}
        };
        fillDensity108.PropertyChanged+=(_,e)=>{
            if(e.Property==TextBox.TextProperty&&!buildingFill108&&fillCover108.IsVisible)UpdateFill108();
        };
        void Part(bool more){
            var next=AdjacentDensity(fillDensity108.Text??"",more);
            if(next.Length<=8)fillDensity108.Text=next;
        }
        fillLess108.Click+=(_,_)=>Part(false);fillMore108.Click+=(_,_)=>Part(true);
        fillOk108.Click+=(_,_)=>CloseFill108(true);fillCancel108.Click+=(_,_)=>CloseFill108(false);
    }
    bool FillCurrent108(FillStart108 start)=>road.Data is {} d&&start.Key==d.Frame.Key&&
        start.Key==session.Doc.View.Key&&book.Serial==start.Serial&&book.Error==null&&
        ViewingRoad&&!Rolling&&!closed;
    void UpdateFill108(){
        if(fillStart108 is not {} start||fillEnd108 is not {} end)return;
        static void Choose(Button[] group,int choice){
            for(int i=0;i<group.Length;i++){
                var button=group[i];bool selected=i==choice;
                button.Foreground=selected?Ink:Text;button.Background=selected?Mint:ButtonBlue;
            }
        }
        int xEase=FillCurve93(fillCenter93),wEase=FillCurve93(fillWidth93);
        Choose(fillCurves108,xEase);Choose(fillWidthCurves93,wEase);Choose(fillKinds108,fillKind108);
        try{
            if(!FillCurrent108(start))throw new InvalidOperationException("谱面有更新，请重新选点。");
            if(!GridDensity.TryNumber(fillDensity108.Text,out _,out int parts))
                throw new InvalidOperationException("节拍密度请填正整数。");
            Shape Endpoint(Shape original,double axis,TextBox input,string label){
                int max=road.FloorMax93-road.FloorMin93;
                if(!int.TryParse(input.Text,NumberStyles.None,CultureInfo.InvariantCulture,out int size)||
                   size<1||size>max||road.FloorLeft91(axis,size) is not int left)
                    throw new InvalidOperationException($"{label}键宽请填 1 至 {max} 的整数。");
                return new Shape(original.Kind,original.Tick,left,size);
            }
            var a=start.First;var b=end;
            double x0=start.Axis,x1=fillEndAxis93;
            if(a.Tick>b.Tick){(a,b)=(b,a);(x0,x1)=(x1,x0);}
            a=Endpoint(a,x0,fillStartWidth93,"起点");b=Endpoint(b,x1,fillEndWidth93,"终点");
            var notes=FillPlan108.Interpolate(road.Data!,a,b,parts,xEase,wEase,fillIds108[fillKind108],
                road.FloorMin93,road.FloorMax93);
            foreach(var step91 in notes)
                if(road.Grid91.X(step91.X+step91.Width*.5,step91.Width) is {} issue91)throw new InvalidDataException(issue91);
            var can=PlacementR8(start.Key,new Request(EditKind.Fill){FillNotes=notes});
            if(!can.Enabled)throw new InvalidOperationException(can.Reason);
            fillNotes108=notes;
            fillCount108.Text=$"共 {notes.Length} 颗";
            fillInfo108.Foreground=Soft;
            static string Site(Shape n)=>$"{n.Tick} t  X {AirUnits110.Number(n.X+n.Width*.5)}";
            fillInfo108.Text=$"{Site(notes[0])}    →    {Site(notes[^1])}";
            fillLess108.IsEnabled=parts>1;fillMore108.IsEnabled=parts<GridDensity.EveryTick;
            fillOk108.IsEnabled=true;
        }catch(Exception ex){
            fillCount108.Text="";fillInfo108.Foreground=Amber;fillInfo108.Text=ex.Message;
            fillLess108.IsEnabled=fillMore108.IsEnabled=true;
            fillOk108.IsEnabled=false;fillNotes108=[];
        }
        fillChart108.Notes=fillNotes108;
        fillChart108.InvalidateVisual();road.InvalidateVisual();
    }
    void ShowFill108(Shape second,double axis){
        if(fillStart108 is not {} start||!FillCurrent108(start)){ClearFill108();return;}
        if(second.Tick==start.First.Tick){RoadReport("请在另一拍放下第二颗。",true);return;}
        buildingFill108=true;
        try{
            fillEnd108=second;keys.Cancel();CloseArrowMenu();ClearBrushHover();
            fillEndAxis93=axis;
            fillCenter93.SelectedIndex=fillWidth93.SelectedIndex=Array.IndexOf(PenCurve.Menu813("slide").Order,0);
            fillStartWidth93.Text=fillEndWidth93.Text=start.First.Width.ToString(CultureInfo.InvariantCulture);
            fillKind108=start.First.Kind switch{Variant.FlickAuto=>2,Variant.ExUp=>1,_=>0};
            fillDensity108.Text=session.Divisions>0?session.Divisions.ToString(CultureInfo.InvariantCulture):"4";
            // Open on the side with the most space beside the two endpoints.
            fillCard108.HorizontalAlignment=start.First.X+second.X+.5*(start.First.Width+second.Width)>16?
                HorizontalAlignment.Left:HorizontalAlignment.Right;
            fillCover108.IsVisible=true;modal=true;stageReadout.Text="";
        }finally{buildingFill108=false;}
        UpdateFill108();fillStartWidth93.Focus();fillStartWidth93.SelectAll();
    }
    void ClearFill108(){
        if(fillStart108==null&&fillAim108==null&&fillEnd108==null)return;
        fillStart108=null;fillEnd108=fillAim108=null;fillNotes108=[];fillChart108.Notes=[];
        if(fillCover108.IsVisible){fillCover108.IsVisible=false;modal=false;}
        if(!closed&&ViewingRoad){RefreshRoadTools();road.InvalidateVisual();}
    }
    void CloseFill108(bool commit){
        if(!fillCover108.IsVisible||fillStart108 is not {} current)return;
        if(commit){
            UpdateFill108();
            if(!fillOk108.IsEnabled||fillNotes108.Length<2)return;
            modal=false;
            try{
                StageCommit(new Request(EditKind.Fill){FillNotes=fillNotes108},current.Key);
            }catch(Exception ex){
                if(FillCurrent108(current)){
                    modal=true;fillInfo108.Text=ex.Message;fillInfo108.Foreground=Amber;return;
                }
                ClearFill108();FocusEditor();RoadReport(ex.Message,true);return;
            }
        }
        ClearFill108();RefreshRoad();FocusEditor();
    }

    bool WantsFill108(SightPlane p,Point at){
        return book.Error==null&&trail==null&&sliceTick==null&&sliceEdit==null&&roadTool is "tap" or "fl";
    }
    Shape? AtFill108(SightPlane p,Point at){
        if(!PerspectiveGeometry.TrySnap(p,road.Data!.Grid,at,0,session.Divisions,out var spot))return null;
        Variant kind=roadTool=="fl"?Variant.FlickAuto:exEnabled?Variant.ExUp:Variant.Tap;
        int width=fillStart108?.First.Width??roadWidth;
        if(road.FloorLeft91(BrushAxis93(p,at,spot.Tick),width) is not int left||
           road.Grid91.X(left+width*.5,width)!=null)return null;
        return new Shape(kind,spot.Tick,left,width);
    }
    void HoverFill108(SightPlane p,Point at){
        var value=AtFill108(p,at);
        if(fillAim108!=value){fillAim108=value;road.InvalidateVisual();}
    }
    void DragFill108(SightPlane p,Point at,bool release){
        HoverFill108(p,at);
        if(!release)return;
        var note=fillAim108;
        DropRoadGrab();
        if(note==null)return;
        if(fillStart108==null){
            fillStart108=new FillStart108(session.Doc.View.Key,book.Serial,note,BrushAxis93(p,at,note.Tick));
            RefreshRoadTools();road.InvalidateVisual();return;
        }
        ShowFill108(note,BrushAxis93(p,at,note.Tick));
    }
    void DrawFill108(DrawingContext dc,SightPlane p){
        if(fillStart108 is {} anchor&&!FillCurrent108(anchor))return;
        void Note(Shape n,bool end){
            if(n.Tick<p.Start||n.Tick>p.Far)return;
            var a=p.Project(n.Tick,n.X);var b=p.Project(n.Tick,n.X+n.Width);
            double h=p.GroundHeight(p.Scale(n.Tick));
            var r=new Rect(a.X+1,a.Y-h*.5,Math.Max(1,b.X-a.X-2),h);
            using var cap91=dc.PushTransform(p.FaceTransform91(p.Scale(n.Tick),ref r));
            using(dc.PushOpacity(end?1:.93))NoteSkin.Draw(dc,n.Kind,n.Width,r);
            if(end)dc.DrawRectangle(null,HintEdge,r.Inflate(1),3,3);
        }
        if(fillNotes108.Length!=0){
            for(int i=fillNotes108.Length-1;i>=0;i--)Note(fillNotes108[i],i==0||i==fillNotes108.Length-1);
        }else if(!fillCover108.IsVisible){
            if(fillStart108 is {} start)Note(start.First,true);
            if((fillAim108??fillEnd108) is {} end)Note(end,false);
        }
    }
}
