using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AStudio;

internal sealed partial class DesktopWindow
{
    sealed record NoteTarget(InputRouter Router,RevisionKey Key,int Index,double RowY,double EdgeX,double LeftX,
        double Origin,double Range,int[] Stack,Viewport Pane,int Lane);
    NoteTarget? quickTarget;
    // Let the final measure pass decide the side. Switching from a compact
    // damage panel to one with directions may increase the card's height.
    sealed class NoteLayer:Panel
    {
        double edge,left,row;
        internal void Place(double x,double x0,double y){
            edge=x;left=x0;row=y;
            InvalidateMeasure();InvalidateArrange();
        }
        double Room(double h)=>Math.Max(0,Math.Max(row,h-row)-15);
        protected override Size MeasureOverride(Size available){
            foreach(var child in Children)
                child.Measure(new Size(Math.Max(0,Math.Min(222,available.Width-8)),Room(available.Height)));
            return default;
        }
        protected override Size ArrangeOverride(Size size){
            double width=size.Width,height=size.Height;
            foreach(var child in Children){
                double w=Math.Min(child.DesiredSize.Width,Math.Max(0,width-8));
                double h=Math.Min(child.DesiredSize.Height,Room(height));
                double x=edge+6;
                if(x+w>width-4)x=left-w-6;
                if(x<4)x=(left+edge-w)*.5;
                double y=height-row-15>=h?row+11:row-h-11;
                child.Arrange(new Rect(Math.Clamp(x,4,Math.Max(4,width-w-4)),
                    Math.Clamp(y,4,Math.Max(4,height-h-4)),w,h));
            }
            return size;
        }
    }
    readonly NoteLayer quickLayer=new(){ClipToBounds=true};
    readonly Border quickCard=new(){IsVisible=false,Background=Brush("#101D2A"),CornerRadius=new CornerRadius(9),
        BorderBrush=Brush("#4B667C"),BorderThickness=new Thickness(1.2),Padding=new Thickness(10,8),Width=221};
    readonly TextBlock quickTitle=Label("",14,Mint),quickInfo=Label("",12,Soft),
        quickLock=Label("",12,Amber),quickKind=Label("谱面属性",11,Soft),quickSize=Label("宽度",11,Soft);
    readonly Dictionary<string,Button> quickButtons=new();
    readonly StackPanel quickFlick=new(),quickEx=new(){Spacing=3},quickWidths=new(){Spacing=3};
    readonly StackPanel quickActions=new(){Spacing=5};
    static readonly IBrush SelectedFace=Brush("#1B514F"),QuickFace=Brush("#213548"),QuickEdge=Brush("#354C5E");
    void CloseQuick(){
        quickTarget=null;
        quickCard.IsVisible=false;
    }
    void QuickOutside(object? sender,PointerPressedEventArgs e){
        if(quickTarget==null||e.Source is Visual v&&(v==quickCard||quickCard.IsVisualAncestorOf(v)))return;
        CloseQuick();
        if(e.Source==canvas&&e.GetCurrentPoint(canvas).Properties.IsLeftButtonPressed&&
           session.Router.Tool is EditTool.Place or EditTool.Erase){
            e.Handled=true;
            canvas.Focus();
        }
    }
    Button QuickButton(string id,string caption,string help){
        var b=new Button{Content=caption,Height=24,MinHeight=20,FontSize=12,Padding=new Thickness(1,0),
            Background=QuickFace,Foreground=Text,BorderBrush=QuickEdge,BorderThickness=new Thickness(1),
            HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center,
            VerticalContentAlignment=VerticalAlignment.Center,CornerRadius=new CornerRadius(4),Focusable=false};
        b.Click+=(_,_)=>QuickRun(id);
        ToolTip.SetTip(b,help);
        quickButtons.Add(id,b);
        return b;
    }
    static Grid QuickRow(params Button[] fields){
        var row=new Grid{ColumnSpacing=3,ColumnDefinitions=new(string.Join(",",Enumerable.Repeat("*",fields.Length)))};
        for(int i=0;i<fields.Length;i++){Grid.SetColumn(fields[i],i);row.Children.Add(fields[i]);}
        return row;
    }
    void AttachQuick(Grid area){
        var stack=new StackPanel{Spacing=4};
        var heading=new Grid{ColumnDefinitions=new("*,24")};
        quickTitle.FontWeight=FontWeight.Bold;
        var close=QuickButton("close","×","收起参数栏  ·  Esc");
        close.FontSize=16;close.Background=Brush("#182A39");
        heading.Children.Add(quickTitle);Grid.SetColumn(close,1);heading.Children.Add(close);
        stack.Children.Add(heading);stack.Children.Add(quickInfo);
        quickLock.TextWrapping=TextWrapping.Wrap;quickLock.MaxLines=3;
        stack.Children.Add(quickLock);
        stack.Children.Add(QuickButton("cycle","同位置 · 下一枚","切换同拍同轨的物件，保留所有原始记录"));
        var settings=new StackPanel{Spacing=3};
        settings.Children.Add(quickKind);
        Button Turn(Variant kind,string caption,string hint)=>QuickButton("turn:"+kind,caption,"谱面属性  ·  "+hint);
        quickFlick.Children.Add(QuickRow(Turn(Variant.FlickAuto,"A","自动"),Turn(Variant.FlickLeft,"L","左"),Turn(Variant.FlickRight,"R","右")));
        quickEx.Children.Add(QuickRow(Turn(Variant.ExUp,"U","上"),Turn(Variant.ExDown,"D","下"),
            Turn(Variant.ExLeft,"L","左"),Turn(Variant.ExRight,"R","右")));
        quickEx.Children.Add(QuickRow(Turn(Variant.ExCentre,"C","中心"),Turn(Variant.ExRotateLeft,"RL","左旋"),
            Turn(Variant.ExRotateRight,"RR","右旋"),Turn(Variant.ExInOut,"IO","由内向外")));
        settings.Children.Add(quickFlick);settings.Children.Add(quickEx);
        settings.Children.Add(quickSize);
        for(int start=1;start<=9;start+=8)
            quickWidths.Children.Add(QuickRow(Enumerable.Range(start,8)
                .Select(w=>QuickButton("width:"+w,w.ToString(),"固定起轨，改为 "+w+" 轨宽")).ToArray()));
        settings.Children.Add(quickWidths);
        quickActions.Children.Add(settings);
        quickActions.Children.Add(QuickRow(QuickButton("left","← 左移","左移一轨"),QuickButton("right","右移 →","右移一轨"),
            QuickButton("copy","复制","复制当前音符到编辑器内")));
        stack.Children.Add(quickActions);
        quickCard.Child=new ScrollViewer{Content=stack,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        quickLayer.Children.Add(quickCard);
        Grid.SetRow(quickLayer,2);area.Children.Add(quickLayer);
        canvas.RequestNote=OpenQuick;
        canvas.SizeChanged+=(_,_)=>CloseQuick();
        AddHandler(PointerPressedEvent,QuickOutside,RoutingStrategies.Tunnel);
    }
    static int[] CardStack(Viewport panel,Frame f,long tick,int lane)=>
        panel.RecordsAt(f,tick).ToArray().Where(n=>n.X<=lane&&lane<n.X+n.Width)
            .Select(n=>n.Index).Reverse().ToArray();
    bool OpenQuick(Viewport panel,CanvasPixel pixel){
        CloseQuick();
        if(modal||closed||session.Router.Captured||session.Router.Control.Pattern!=null||
           session.Viewing!=null||patternBar?.IsVisible==true)return false;
        var f=session.Doc.View;
        if(displayed!=f.Key||!panel.Matches(f.Key))throw new ChartEditException("STALE","请在当前谱面重新点选");
        ChartPoint hit;
        try{hit=panel.InspectStack(f,pixel);}
        catch(ChartEditException ex)when(ex.Code=="MISS"){return false;}
        var router=session.Router;
        int[] stacked=CardStack(panel,f,hit.Tick,hit.Lane);
        if(stacked.Length==0)return false;
        int index=stacked[0];
        if(stacked.Length==2&&f.NativeLayers&&stacked.All(i=>f.Items[i].Reference!=null)){
            var picked=InputRouter.HalfLayer(f.Items[stacked[0]],f.Items[stacked[1]],pixel.Y,panel.Y(hit.Tick));
            if(picked!=null)index=picked.Index;
            else if(router.Control.Selection is [var selected]&&stacked.Contains(selected))index=selected;
        }
        router.Control.SelectAt(f.Key,false,index);
        var item=f.Items[index];
        session.ReleaseAnchor();router.ClearAnchor();session.Cursor=null;
        session.LocatedAt(item.Tick);
        quickTarget=new(router,f.Key,index,panel.Y(item.Tick),panel.X(item.X+item.Width),panel.X(item.X),panel.Origin,panel.Range,stacked,panel,hit.Lane);
        session.Notify(item.Reference==null?"已查看只读音符，原数据受保护。":
            "已选中 #"+index+"  ·  选择工具下可拖动两端改宽，拖中间移动。Alt + 右键设锚点。");
        RefreshQuick();
        return true;
    }
    bool QuickCurrent(NoteTarget key){
        var router=session.Router;
        var f=session.Doc.View;
        return !closed&&!modal&&router==key.Router&&f.Key==key.Key&&router.Control.Selection is [var id]&&id==key.Index&&
            (uint)id<(uint)f.Items.Length&&!router.Captured&&router.Control.Preview.IsEmpty&&
            router.Control.Pattern==null&&session.Viewing==null&&session.Origin==key.Origin&&session.Range==key.Range;
    }
    void CheckQuick(){
        if(quickTarget is {} snap&&!QuickCurrent(snap))CloseQuick();
    }
    void RefreshQuick(){
        if(quickTarget is not {} snap||!QuickCurrent(snap)){CloseQuick();return;}
        var note=session.Doc.View.Items[snap.Index];
        var shape=note.Reference?.Short;
        bool locked=shape==null,limited=shape?.Kind==Variant.Flick;
        bool flick=shape?.Type==3&&!limited,ex=shape?.Type==2;
        string name=shape==null?DeskPaint.ProtectedName(note.Kind):ex?"ExTAP "+shape.Dir:shape.Type==3?"FLICK "+shape.Dir:
            shape.Kind switch{Variant.Tap=>"TAP",Variant.AirUC=>"AIR UC",Variant.Damage=>"DAMAGE",_=>shape.Kind.ToString()};
        quickTitle.Text=$"{name}   #{note.Index}";
        ToolTip.SetTip(quickTitle,note.Location);
        quickTitle.Foreground=locked?Soft:ex?Amber:shape?.Type==3?Mint:shape?.Kind switch{
            Variant.AirUC=>Brush("#88EA9B"),Variant.Damage=>Brush("#71ADFF"),_=>Brush("#FF908B")};
        quickInfo.Text=$"Tick {note.Tick}   ·   X{note.X:D2}   ·   宽 {note.Width}";
        quickLock.IsVisible=locked||limited;
        quickLock.Text=locked?"只读 · "+(note.Block??"受保护的原始记录"):limited?"原谱 FLICK N 仅支持横移。":"";
        ToolTip.SetTip(quickLock,quickLock.Text);
        quickActions.IsVisible=!locked;
        quickFlick.IsVisible=flick;quickEx.IsVisible=ex;quickKind.IsVisible=flick||ex;
        quickWidths.IsVisible=quickSize.IsVisible=!limited&&!locked;
        foreach(var (id,b) in quickButtons){
            if(id=="close")continue;
            if(id=="cycle"){
                b.IsVisible=snap.Stack.Length>1;
                b.Content=$"重叠 {Array.IndexOf(snap.Stack,note.Index)+1} / {snap.Stack.Length}   ·   查看下一枚 →";
                continue;
            }
            bool current=id=="width:"+note.Width||id=="turn:"+shape?.Kind;
            b.Background=current?SelectedFace:QuickFace;
            b.BorderBrush=current?Mint:QuickEdge;
            b.Foreground=current?Mint:Text;
            b.IsEnabled=!locked&&!current&&(id=="copy"?snap.Router.Status(snap.Key,"selection.copy").Enabled:
                inspector.AllowsQuick(id));
        }
        quickCard.Width=Math.Max(0,Math.Min(222,canvas.Bounds.Width-8));
        quickCard.IsVisible=true;
        quickLayer.Place(snap.EdgeX,snap.LeftX,snap.RowY);
    }
    void QuickRun(string id){
        if(id=="close"){CloseQuick();canvas.Focus();return;}
        if(quickTarget is not {} target||!QuickCurrent(target)){CloseQuick();return;}
        if(!quickButtons.TryGetValue(id,out var control)||!control.IsEnabled)return;
        Safe(()=>{
            var router=target.Router;
            var before=session.Doc.View;
            if(id=="cycle"&&target.Stack.Length>1){
                int next=target.Stack[(Array.IndexOf(target.Stack,target.Index)+1)%target.Stack.Length];
                router.Control.SelectAt(before.Key,false,next);
                var row=before.Items[next];
                var lane=(target.EdgeX-target.LeftX)/before.Items[target.Index].Width;
                var x=target.LeftX+(row.X-before.Items[target.Index].X)*lane;
                quickTarget=target with{Index=next,LeftX=x,EdgeX=x+row.Width*lane};
                session.Notify($"正在查看同位置物件 #{next}   ·   {row.Location}");
                RefreshQuick();return;
            }
            if(before.Items[target.Index].Reference==null||!QuickCurrent(target))return;
            if(!DeskCommands.Execute(router,session.Doc,target.Key,id))return;
            var frame=session.Doc.View;
            if(id=="copy"){
                session.Notify($"已复制 #{target.Index} 到编辑器剪贴板");return;
            }
            var item=frame.Items[target.Index];
            if(frame.Key.Document!=target.Key.Document||frame.Key.Revision!=target.Key.Revision+1||
                item.Tick!=before.Items[target.Index].Tick||item.Index!=target.Index){CloseQuick();Redraw();return;}
            router.Control.SelectAt(frame.Key,false,item.Index);
            session.LocatedAt(item.Tick);
            var width=(target.EdgeX-target.LeftX)/before.Items[item.Index].Width;
            double left=target.LeftX+(item.X-before.Items[item.Index].X)*width;
            int hitLane=Math.Clamp(target.Lane,item.X,item.X+item.Width-1);
            quickTarget=target with{Key=frame.Key,LeftX=left,EdgeX=left+width*item.Width,Lane=hitLane,
                Stack=CardStack(target.Pane,frame,item.Tick,hitLane)};
            session.Notify($"已修改 #{item.Index}  ·  Tick {item.Tick}   X{item.X:D2}   宽 {item.Width}  ·  Ctrl+Z 可撤销");
            RefreshQuick();
        });
    }
}
