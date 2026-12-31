using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
namespace AStudio;

internal sealed partial class DesktopWindow
{
    internal sealed partial class LibraryDialog:Window
    {
        readonly DeskStore owner;
        readonly string current;
        readonly TextBox query=Field("按稿名或编号查找"),alias=Field("输入显示名称");
        readonly ListBox list=new(){Background=Ink,BorderThickness=new Thickness(0)};
        readonly TextBlock tally=Line("",12,Soft),title=Line("",17,Mint),meta=Line("",13,Text),
            notice=Line("",12,Soft),tip=Line("",12,Soft);
        readonly TextBox identity=new(){IsReadOnly=true,TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=Soft,
            AcceptsReturn=true,BorderThickness=new Thickness(0),Background=PanelBlue,Padding=new Thickness(0,4)};
        readonly FieldClipboard queryIO,aliasIO;
        readonly Button back=Command("返回画布"),detail=Command("详情 / 改名"),blank=Command("新建工程"),
            enter=Command("打开谱面"),rename=Command("保存名称"),undo=Command("还原"),refresh=Command("刷新"),
            reload=Command("刷新"),inspect=Command("预检"),browse813=Command("选工程…"),
            pick=Command("选音频…"),remove=Command("还原");
        readonly TextBox location=Field("");
        readonly ComboBox choices=new(){PlaceholderText="请选择收件夹中的谱面",FontSize=13,
            Height=34,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        readonly TextBlock filename=Line("",13,Text),songInfo=Line("",12,Soft),nameLabel=Line("",13,Text);
        readonly Button audioField=Command(""),useOther91=Command("");
        readonly CheckBox editableR8=new(){Content="转换可编辑的 Tap、长线和 AIR 箭头",FontSize=13,Foreground=Text};
        readonly StackPanel chartFields=new(){Spacing=9},names=new(){Spacing=7},description=new(){Spacing=6};
        readonly Border summaryBlock=new(){BorderThickness=new Thickness(0,1,0,0),BorderBrush=ButtonBlue,
            Padding=new Thickness(0,9,0,0),Margin=new Thickness(0,3,0,0)};
        readonly Border panel=new(){Background=PanelBlue,CornerRadius=new CornerRadius(8),Padding=new Thickness(14,12)};
        readonly ScrollViewer scroll=new();
        internal DesktopWindow? Editor {get;init;}
        internal bool Committed {get;private set;}
        bool creating,expanded,automatic;
        bool Imported=>choices.SelectedIndex>=0;
        bool Naming=>creating&&!Imported||offer is {Existing:false}&&DeskSeeds.IsCopy(offer.Plan.Id);
        DeskStore.Sheet[] all=[];
        DeskStore.Sheet? selected;
        readonly Button repair=Command("核对空白首代");
        DeskStore.BlankRegistration? checkedFirst;
        bool filling;
        string appliedQuery="";
        string? recent;
        static Button Command(string label)=>new(){Content=label,Padding=new Thickness(13,3),Height=33,
            Background=ButtonBlue,Foreground=Text,CornerRadius=new CornerRadius(5),FontSize=13,
            VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center};
        static TextBlock Line(string t,double size,IBrush brush)=>new(){Text=t,FontSize=size,Foreground=brush,
            TextWrapping=TextWrapping.Wrap,LineHeight=size+6};
        static TextBox Field(string label)=>new(){Watermark=label,Height=34,FontSize=13,
            Foreground=Text,Padding=new Thickness(9,4),VerticalContentAlignment=VerticalAlignment.Center};
        static void Cell(Grid g,Control c,int row=0,int col=0){
            Grid.SetColumn(c,col);Grid.SetRow(c,row);g.Children.Add(c);
        }
        internal LibraryDialog(DeskStore store,string track){
            owner=store;current=track;
            Title="打开谱面  ·  "+DeskIdentity.Name;
            Background=Ink;Foreground=Text;FontFamily=EditorFonts.Family;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Width=850;Height=528;MinWidth=710;MinHeight=460;
            var page=new Grid{Margin=new Thickness(20,16),RowDefinitions=new RowDefinitions("Auto,*,Auto,Auto"),
                RowSpacing=12};
            var heading=new Grid{ColumnDefinitions=new ColumnDefinitions("Auto,*,Auto"),ColumnSpacing=12};
            Cell(heading,Line("打开谱面",20,Mint));tally.VerticalAlignment=VerticalAlignment.Center;
            Cell(heading,tally,0,1);Cell(heading,refresh,0,2);Cell(page,heading);
            var split=new Grid{ColumnDefinitions=new ColumnDefinitions("228,*"),ColumnSpacing=14};
            var left=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),RowSpacing=8};
            Cell(left,query);Cell(left,list,1);Cell(split,left);
            var right=new StackPanel{Spacing=9};
            chartFields.Children.Add(Line("谱面文件",14,Mint));
            location.IsReadOnly=true;location.Foreground=Soft;location.FontSize=12;
            chartFields.Children.Add(location);
            var chartRow=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto,Auto,Auto"),ColumnSpacing=6};
            foreach(var b in new[]{reload,inspect,browse813})b.Padding=new Thickness(10,3);
            Cell(chartRow,choices);Cell(chartRow,reload,0,1);Cell(chartRow,inspect,0,2);Cell(chartRow,browse813,0,3);
            chartFields.Children.Add(chartRow);
            chartFields.Children.Add(editableR8);
            right.Children.Add(chartFields);
            var audioTop=new Grid{ColumnDefinitions=new ColumnDefinitions("Auto,*"),ColumnSpacing=12,Margin=new Thickness(0,4,0,0)};
            songInfo.HorizontalAlignment=HorizontalAlignment.Right;songInfo.VerticalAlignment=VerticalAlignment.Center;
            Cell(audioTop,Line("音频文件",14,Mint));Cell(audioTop,songInfo,0,1);
            right.Children.Add(audioTop);
            var audioRow=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto,Auto,Auto"),ColumnSpacing=6};
            filename.MaxLines=1;filename.TextWrapping=TextWrapping.NoWrap;filename.TextTrimming=TextTrimming.CharacterEllipsis;
            audioField.HorizontalAlignment=HorizontalAlignment.Stretch;audioField.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            audioField.Height=34;audioField.Content=filename;audioField.Background=Ink;audioField.Padding=new Thickness(10,4);
            audioField.BorderThickness=new Thickness(1);audioField.BorderBrush=Soft;
            Cell(audioRow,audioField);Cell(audioRow,pick,0,1);Cell(audioRow,remove,0,2);Cell(audioRow,useOther91,0,3);
            useOther91.Click+=(_,_)=>{
                if(!useOther91.IsVisible||!useOther91.IsEnabled)return;
                sourceSound=sourceSound==preferred91?bundled91:preferred91;
                problem=null;Edited();
            };
            right.Children.Add(audioRow);
            names.Children.Add(nameLabel);names.Children.Add(alias);
            var actions=Row(7);actions.Children.Add(rename);actions.Children.Add(undo);
            description.Children.Add(actions);description.Children.Add(tip);description.Children.Add(identity);
            names.Children.Add(description);right.Children.Add(names);
            AddTimingFields(right);
            title.FontSize=14;title.MaxLines=2;title.TextTrimming=TextTrimming.CharacterEllipsis;
            summaryBlock.Child=new StackPanel{Spacing=4,Children={title,meta,repair}};
            right.Children.Add(summaryBlock);
            scroll.Content=right;
            panel.Child=scroll;
            Cell(split,panel,0,1);Cell(page,split,1);
            // Leave room for the name and preflight summary at 710 x 460.
            // Long diagnostics and the expanded details remain scrollable.
            page.SizeChanged+=(_,e)=>{
                bool compact=e.NewSize.Height<476;
                page.RowSpacing=compact?7:12;
                right.Spacing=chartFields.Spacing=compact?5:9;
                names.Spacing=compact?4:7;
                panel.Padding=new Thickness(14,compact?7:12);
            };
            notice.MaxLines=2;notice.TextTrimming=TextTrimming.CharacterEllipsis;Cell(page,notice,2);
            var footer=new Grid{ColumnDefinitions=new ColumnDefinitions("Auto,Auto,*,Auto,Auto"),ColumnSpacing=9};
            enter.Foreground=Ink;enter.Background=Mint;enter.MinWidth=112;
            Cell(footer,blank);Cell(footer,detail,0,1);
            Cell(footer,back,0,3);Cell(footer,enter,0,4);Cell(page,footer,3);
            Content=page;
            void Failed(string reason){Edited();Message(reason,true);}
            queryIO=new(this,query,160,Failed,Edited,()=>selected?.Id,Edited);
            aliasIO=new(this,alias,120,Failed,Edited,()=>selected?.Binding,Edited);
            bpmIO=new(this,newBpm,40,Failed,Edited,()=>path,Edited);
            offsetIO=new(this,newOffset,16,Failed,Edited,()=>path,Edited);
            _=new FieldClipboard(this,identity,1024,Failed,context:()=>selected?.Binding);
            _=new FieldClipboard(this,location,4096,Failed,context:()=>location.Text);
            list.ItemTemplate=new FuncDataTemplate<DeskStore.Sheet>((s,_)=>Item(s));
            list.SelectionChanged+=(_,_)=>{if(!filling)ShowSelected();};
            query.PropertyChanged+=(_,e)=>{
                if(filling||e.Property!=TextBox.TextProperty)return;
                if((query.Text?.Trim()??"")!=appliedQuery)Filter(selected?.Id);
                else Edited();
            };
            alias.PropertyChanged+=(_,e)=>{
                if(e.Property==TextBox.TextProperty&&!filling){automatic=false;problem=null;Edited();}
            };
            refresh.Click+=(_,_)=>{queryIO.Invalidate(true);aliasIO.Invalidate(true);LoadRows(selected?.Id??current);};
            repair.Click+=(_,_)=>CompleteFirst();
            enter.Click+=(_,_)=>Accept();
            detail.Click+=(_,_)=>{
                expanded=!expanded;Edited();
                if(expanded){alias.Focus();alias.SelectAll();alias.BringIntoView();}
                else scroll.ScrollToHome();
            };
            blank.Click+=(_,_)=>{if(creating)LoadRows(current);else BeginNew();};
            back.Click+=(_,_)=>{Retire();Close();};
            Closed+=(_,_)=>Retire();
            rename.Click+=(_,_)=>SaveName();
            undo.Click+=(_,_)=>{alias.Text=selected?.Name??"";aliasIO.ClearHistory();Edited();};
            choices.SelectionChanged+=(_,_)=>{if(!filling&&Imported)_=Check();};
            editableR8.IsCheckedChanged+=(_,_)=>{if(!filling&&Imported)_=Check();};
            inspect.Click+=(_,_)=>_=Check();
            reload.Click+=(_,_)=>RefreshChoices();
            browse813.Click+=(_,_)=>ChooseFile(true);
            pick.Click+=(_,_)=>ChooseFile(false);audioField.Click+=(_,_)=>ChooseFile(false);
            remove.Click+=(_,_)=>SelectFile(null);
            KeyDown+=(_,e)=>{
                if(e.Handled||choices.IsDropDownOpen)return;
                if(e.Key==Key.Escape){e.Handled=true;Retire();Close();return;}
                if(e.Key!=Key.Enter||e.Source is Button||choices.IsFocused)return;
                e.Handled=true;
                if(alias.IsFocused&&expanded){if(rename.IsEnabled)SaveName();return;}
                if(enter.IsEnabled)Accept();
            };
            LoadRows(current);
        }
        Control Item(DeskStore.Sheet? item){
            // Avalonia clears the data context of a recycled container before rebinding.
            if(item==null)return new Border();
            string mark=item.Binding==null?"登记异常":item.Id==current?"当前稿":item.Id==recent?"上次":
                item.Last is {} v?$"r{v.Revision}":"已登记";
            var badge=Line(item.Name,14,item.Binding==null?Amber:Text);
            badge.MaxLines=1;badge.TextWrapping=TextWrapping.NoWrap;badge.TextTrimming=TextTrimming.CharacterEllipsis;
            var note=Line(mark+"   ·   "+item.Id[2..12],12,item.Binding==null?Amber:Soft);
            var row=new StackPanel{Width=188,Spacing=2,Children={badge,note}};
            return row;
        }
        void LoadRows(string? prefer){
            try{
                all=owner.Catalog();
                recent=all.FirstOrDefault(x=>x.Access>0&&x.Binding!=null)?.Id;
            }catch(Exception ex){
                all=[];recent=null;Filter(null);Message(ex.Message,true);return;
            }
            Filter(prefer);
        }
        void Filter(string? prefer){
            string key=appliedQuery=query.Text?.Trim()??"";
            var subset=all.Where(e=>(e.Name+" "+e.Id).Contains(key,StringComparison.OrdinalIgnoreCase)).ToArray();
            filling=true;
            try{
                list.IsEnabled=true;
                list.SelectedIndex=-1;
                list.ItemsSource=subset;
                int index=Array.FindIndex(subset,e=>e.Id==prefer);
                list.SelectedIndex=index<0?(subset.Length>0?0:-1):index;
                if(list.SelectedIndex>=0)list.ScrollIntoView(list.SelectedIndex);
                tally.Text=$"{subset.Length} / {all.Length} 份　·　按最近打开排序";
            }finally{filling=false;}
            ShowSelected();
        }
        void Message(string text,bool error=false){
            notice.Text=text;notice.Foreground=error?Amber:Soft;
            notice.IsVisible=text.Length!=0;
        }
        void ShowSelected()=>SelectLocal(list.SelectedItem as DeskStore.Sheet,false);
        void BeginNew(){
            SelectLocal(null,true);alias.Focus();alias.SelectAll();
        }
        void SelectLocal(DeskStore.Sheet? sheet,bool isNew){
            bool keep=sheet!=null&&sheet.Id==selected?.Id;
            ResetTiming();
            ++sequence;checking=false;offer=null;problem=null;checkError=null;
            if(!keep)path=null;
            sourceSound=null;creating=isNew;expanded=keep&&expanded;automatic=isNew;
            aliasIO.Invalidate(true);queryIO.Invalidate(true);
            selected=sheet;
            checkedFirst=null;
            repair.IsVisible=sheet is {Binding:null};
            repair.Content="核对空白首代";
            filling=true;
            try{
                if(sheet==null)list.SelectedIndex=-1;
                editableR8.IsChecked=false;
                // New projects start with no chart, even if the inbox is unavailable.
                if(isNew){
                    picked813=null;choices.SelectedIndex=-1;choices.ItemsSource=null;
                }else Populate(null,null);
                identity.Text=sheet==null?"":sheet.Id+(sheet.Binding is {} bound?"\nSHA-256  "+bound.Source:"");
                alias.Text=sheet?.Name??"";
                aliasIO.ClearHistory();
                if(sheet?.Binding is {} link&&ProjectSound813.TryRead(sheet.Id,link.Source,out var sound))sourceSound=sound;
            }catch(Exception e){problem=e.Message;}
            finally{filling=false;}
            scroll.ScrollToHome();Edited();
        }
        bool Changed()=>expanded&&selected?.Binding!=null&&alias.Text!=selected.Name;
        bool Awaiting()=>queryIO.Reading||queryIO.NeedsInput||aliasIO.Reading||aliasIO.NeedsInput||
            NewSheet&&(bpmIO.NeedsInput||offsetIO.NeedsInput);
        void Edited(){
            if(filling||retired)return;
            bool changed=Changed(),validName=DeskStore.GoodName(alias.Text);
            bool free=!picking&&preparation==null,ready=selected?.Binding!=null;
            bool canSwitch=free&&!changed&&!Awaiting();
            bool canOpen=Imported?offer!=null:creating||ready;
            timingRow.IsVisible=NewSheet;
            timingRow.IsEnabled=free;
            string? invalid=NewSheet?ReadTiming(out _,out _):null;
            bool native=choices.SelectedItem is string file&&file.EndsWith(".mgxc",StringComparison.OrdinalIgnoreCase);
            chartFields.IsVisible=summaryBlock.IsVisible=!creating;
            panel.VerticalAlignment=creating?VerticalAlignment.Top:VerticalAlignment.Stretch;
            names.IsVisible=Naming||expanded;description.IsVisible=expanded;
            nameLabel.Text=expanded?"显示名称":"工程名称";
            alias.IsEnabled=free;undo.IsEnabled=free&&(changed||aliasIO.NeedsInput);
            repair.IsEnabled=repair.IsVisible&&canSwitch;
            rename.IsEnabled=free&&changed&&!Awaiting()&&validName;
            detail.IsVisible=ready;detail.IsEnabled=canSwitch;detail.Content=expanded?"收起详情":"详情 / 改名";
            blank.Content=creating?"返回列表":"新建工程";
            enter.IsEnabled=canOpen&&!checking&&canSwitch&&(!Naming||validName)&&invalid==null;
            blank.IsEnabled=browse813.IsEnabled=choices.IsEnabled=reload.IsEnabled=canSwitch;
            editableR8.IsVisible=native;editableR8.IsEnabled=canSwitch;
            inspect.IsEnabled=Imported&&canSwitch&&!checking;
            refresh.IsEnabled=query.IsEnabled=list.IsEnabled=free&&!changed;
            audioField.IsEnabled=pick.IsEnabled=canSwitch&&(!repair.IsVisible)&&(ready||creating||Imported);
            useOther91.IsVisible=path==null&&offer?.Project!=null&&bundled91!=null&&preferred91!=bundled91;
            useOther91.IsEnabled=canSwitch;
            useOther91.Content=sourceSound==preferred91?"用包内":"用本机";
            remove.IsVisible=path!=null;remove.IsEnabled=canSwitch;
            remove.Content=sourceSound?.Song!=null?"还原":"清空";
            string? song=path==null?sourceSound?.Song:Path.GetFileName(path);
            filename.Text=song??"请选择音频文件";filename.Foreground=song==null?Soft:Text;
            ToolTip.SetTip(audioField,path??song);
            pick.Content=song==null?"选音频…":"重选音频…";
            string from=path!=null?"已自选":offer?.Project?.Song!=null&&sourceSound==bundled91?"工程内置":song!=null?"已关联":"";
            songInfo.Text=(sourceSound!=null?from+(from==""?"":"  ·  ")+$"Offset {sourceSound.OffsetMs} ms":from);
            tip.Text=changed&&!validName?"名称为 1 至 60 个字符，首尾不能留空。":"仅修改本机显示名称，保留原文件和编辑历史。";
            tip.Foreground=changed&&!validName?Amber:Soft;
            if(Imported)ShowImport();
            else if(creating){
                enter.Content="创建工程";title.Text=meta.Text="";
                songInfo.Text=TimingStatus();
                Message("");
            }else if(selected is {} s){
                title.Text=s.Name;
                meta.Text=s.Binding==null?"登记异常，暂时无法打开":(s.Id==current?"当前稿":"本地存档")+
                    (s.Last is {} m?$"  ·  r{m.Revision}  ·  视野 {Math.Floor(m.Origin):0} – {Math.Ceiling(m.Origin+m.Range):0}":"");
                enter.Content=s.Id==current?(path==null?"回到当前稿":"应用音频"):(path==null?"打开谱面":"打开并应用");
                Message(path!=null?"确认后仅更换所选谱面的音频，保留原 Offset。":
                    "点「选工程…」打开 .astudio 或 .mgxc，也可以直接从收件夹选择。");
                if(!string.IsNullOrEmpty(s.Warning))Message(s.Warning,true);
            }else{
                title.Text=all.Length>0?"没有匹配的谱面":"还没有自定义谱面";
                meta.Text="点「新建工程」选曲并命名，或点「选工程…」打开已有文件。";
                enter.Content="打开谱面";
                Message("支持 .astudio 整合工程和 .mgxc 谱面。");
            }
            if(Awaiting())Message(queryIO.Reading||aliasIO.Reading||bpmIO.Reading||offsetIO.Reading?"正在读取剪贴板…":"请重新输入，或刷新列表以继续。",true);
            else if(changed)Message("点「保存名称」确认，或点「还原」再切换。",true);
            else if(preparation!=null)Message("正在核对谱面与音频…");
            else if(problem!=null)Message(problem,true);
            else if(invalid!=null)Message(invalid,true);
            else if(NewSheet&&audioError!=null)Message(audioError,true);
            else if(Naming&&!validName&&alias.Text is {Length:>0})Message("名称限 1 至 60 个字符，首尾不留空。",true);
            ToolTip.SetTip(notice,notice.Text);
        }
        void SaveName(){
            if(selected==null||Awaiting()||!DeskStore.GoodName(alias.Text)||!Changed())return;
            try{
                var copy=owner.NameSheet(selected,alias.Text!);
                if(Editor!=null&&copy.Id==current)Editor.savedName=copy.Name;
                filling=true;
                try{query.IsEnabled=true;query.Text="";}finally{filling=false;}
                LoadRows(copy.Id);
                if(selected?.Id!=copy.Id)throw new IOException("名称已记录，请刷新列表重新载入。");
                Message("显示名称已保存，谱面修订没有改变。");
            }catch(Exception ex){Message(ex.Message,true);}
        }
        void CompleteFirst(){
            if(Changed()||Awaiting()||selected is not {Binding:null} item)return;
            try{
                if(checkedFirst==null){
                    var check=owner.CheckBlankRegistration(item.Id);
                    identity.Text=item.Id+"\nSHA-256  "+check.Plan.Hash;
                    checkedFirst=check;
                    repair.Content="补全 r0 登记";
                    Message("已核对空白起点、首代和空日志。再点「补全 r0 登记」仅添加缺少的登记文件。");
                    return;
                }
                if(checkedFirst.Plan.Id!=item.Id)throw new InvalidOperationException("选择有变化，请重新核对。");
                owner.CompleteBlankRegistration(checkedFirst);
                LoadRows(item.Id);
                Message("已补全空白首代登记，谱面与历史保持原样。可打开或修改名称。");
            }catch(Exception ex){
                checkedFirst=null;
                repair.Content="核对空白首代";
                Message(ex.Message,true);
            }
        }
    }
}
