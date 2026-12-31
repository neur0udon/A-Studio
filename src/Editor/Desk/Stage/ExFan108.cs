using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // The toolbar sets a brush default. This control edits only the selected
    // project path or the current writable Tap in the native working copy.
    bool? InspectorEx110(CoordEdit110 item){
        if(item.Locked||item.Input!=null||item.Sky||item.Action!=null||book.Error!=null)return null;
        if(item.Path is {} path)return path is {Pen:"hold" or "slide"} or {Pen:"tap",Nodes.Length:1}?path.Ex:null;
        var frame=session.Doc.View;
        if(frame.WorkingCopy&&frame.NativeLayers&&(uint)item.Row<frame.Items.Length&&
           frame.Items[item.Row].Reference?.Short is {Type:1 or 2} tap)return tap.Type==2;
        return null;
    }
    CheckBox? ExCheck110(CoordEdit110 item,TextBlock caption,Func<bool> current){
        if(InspectorEx110(item) is not bool original)return null;
        static string Title(InkPath path)=>(path.Ex?"EX ":"")+(path.Pen switch{"tap"=>"Tap","hold"=>"Hold",_=>"Slide"});
        var box=new CheckBox{
            Name="noteEx110",Content="EX",IsChecked=original,IsThreeState=false,IsEnabled=item.Path?.Nodes[0].Guide!=true&&item.Path?.SharedHead813!=true,
            VerticalAlignment=VerticalAlignment.Center,MinHeight=26,Height=30,MinWidth=68,
            Foreground=original?ExOn:Text,FontSize=14,FontWeight=FontWeight.SemiBold
        };
        Avalonia.Automation.AutomationProperties.SetName(box,"当前音符 EX");
        ToolTip.SetTip(box,"只修改当前音符，不改变新建音符的 EX 设置");
        bool restore=false;
        syncExR5=()=>{
            if(!current()||coords110?.Path is not {} p)return;
            restore=true;
            try{
                box.IsEnabled=!p.Nodes[0].Guide&&!p.SharedHead813;
                box.IsChecked=p.Ex;
                box.Foreground=p.Ex?ExOn:Text;
                caption.Text=Title(p);
            }finally{restore=false;}
        };
        box.IsCheckedChanged+=(_,_)=>{
            if(restore||setting110||writingCoord110||!current())return;
            var enable=box.IsChecked==true;
            bool saved=original;
            try{
                FlushCoord110();
                if(!current()||coords110 is not {} live||!CoordLive110(live)||
                    InspectorEx110(live) is not bool existing)return;
                saved=existing;
                if(invalidCoord110||enable==existing)return;
                writingCoord110=true;
                string name;
                if(live.Path is {} path){
                    var next=path with{Ex=enable,TapEffectR8=enable?path.TapEffectR8:null};
                    StorePath110(live,next);
                    name=Title(next);
                }else{
                    var request=new Request(EditKind.SetEx,Kind:enable?Variant.ExUp:Variant.Tap);
                    var allowed=StageRouter.Control.Can(live.Key,request);
                    if(!allowed.Enabled)throw new InvalidDataException(allowed.Reason);
                    StageCommit(request,live.Key);
                    // SetEx rewrites the record at the end of the native layer.
                    // Never reuse its old row, even if it still looks editable.
                    var frame=session.Doc.View;
                    if(StageRouter.Control.Selection is not [var row]||
                       frame.Items[row].Reference?.Short is not {Type:1 or 2} tap||
                       (tap.Type==2)!=enable||tap.Tick!=live.A.Tick||tap.X!=live.A.X||tap.Width!=live.A.Width)
                        throw new InvalidOperationException("音符已变更，请重新选中。");
                    name=NoteName110(tap);
                    // The rewritten record only contains the integer anchor.
                    // Keep the already verified inspector position, including its fractional X.
                    coords110=live with{Row=row,Key=frame.Key,Serial=book.Serial};
                }
                coords110=coords110! with{Name=name};
                caption.Text=name;saved=enable;
                if(live.Path==null)checkpoint.Flush();
                coordStatus110.Text="已保存";coordStatus110.Foreground=Mint;
            }catch(Exception error){
                coordInfo110.Text=error.Message;coordInfo110.Foreground=Amber;
                coordStatus110.Text="未保存";coordStatus110.Foreground=Amber;
                RoadReport(error.Message,true);
            }finally{
                writingCoord110=false;
                if(current()){
                    restore=true;
                    try{box.IsChecked=saved;box.Foreground=saved?ExOn:Text;}finally{restore=false;}
                    if(coords110 is {} actual&&!CoordLive110(actual))CloseCoord110();
                }
            }
        };
        return box;
    }
}
