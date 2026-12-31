using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ship=AStudio.HddExport816;

namespace AStudio;

internal sealed partial class DesktopWindow
{
    // Modal during generation. The worker receives only a frozen exchange
    // snapshot, an immutable audio binding and a copy of the visible settings.
    internal sealed class HddDialog816:Window
    {
        readonly byte[] chart;
        readonly ProjectSound813.State sound;
        readonly DeskPrefs prefs;
        readonly string track,exports;
        readonly TextBox title=Field("hddTitle","曲名"),artist=Field("hddArtist","曲师，可留空"),
            designer=Field("hddDesigner","谱师，可留空"),id=Field("hddId","曲号",4),
            option=Field("hddOption","Axxx",4),level=Field("hddLevel","14+",3);
        readonly ComboBox difficulty=new(){Name="hddDifficulty",ItemsSource=Ship.Difficulties,FontSize=13,
            Foreground=Text,Height=34,HorizontalAlignment=HorizontalAlignment.Stretch};
        readonly StackPanel fields=new(){Spacing=9};
        readonly TextBlock toolName=Label("",13),coverName=Label("",13),gameName=Label("",13);
        readonly TextBlock message=new(){Name="hddStatus",Foreground=Soft,TextWrapping=TextWrapping.Wrap,
            LineHeight=19,FontSize=13,VerticalAlignment=VerticalAlignment.Center};
        readonly ProgressBar activity=new(){Height=3,Foreground=Mint,IsVisible=false};
        readonly Button open=Action("hddOpen","打开目录"),back=Action("hddBack","返回"),
            build=Action("hddExport","仅导出"),install=Action("hddInstall","导出并安装");
        readonly List<FieldClipboard> clips=[];
        string tool,toolHash=Ship.KnownTool,autoOption;
        string? jacket,game;
        Ship.Options? exported;
        internal Ship.Built? Result{get;private set;}
        CancellationTokenSource? running;
        bool selecting,retired;
        static TextBox Field(string key,string caption,int limit=80)=>new(){
            Name=key,Watermark=caption,MaxLength=limit,FontSize=14,Height=34,Padding=new Thickness(9,4),
            Foreground=Text,Background=Ink,VerticalContentAlignment=VerticalAlignment.Center
        };
        static Button Action(string key,string caption)=>new(){Name=key,Content=caption,Padding=new Thickness(13,3),
            Height=34,CornerRadius=new CornerRadius(5),Background=ButtonBlue,Foreground=Text,FontSize=13,
            HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
        static Grid Line(string widths,params Control[] controls){
            var g=new Grid{ColumnDefinitions=new ColumnDefinitions(widths),ColumnSpacing=10};
            for(int i=0;i<controls.Length;i++){Grid.SetColumn(controls[i],i);g.Children.Add(controls[i]);}
            return g;
        }
        static TextBlock Caption(string caption)=>Label(caption,13,Soft);
        static StackPanel Tagged(string caption,Control field){
            var p=new StackPanel{Spacing=4};p.Children.Add(Caption(caption));p.Children.Add(field);return p;
        }
        internal HddDialog816(byte[] chart,ProjectSound813.State sound,string exports,DeskPrefs prefs,
            string track,string name){
            this.chart=chart;this.sound=sound;this.exports=exports;this.prefs=prefs;this.track=track;
            Title="HDD 曲包  ·  "+DeskIdentity.Name;Background=Ink;Foreground=Text;FontFamily=EditorFonts.Family;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Width=660;Height=548;MinWidth=540;MinHeight=406;
            var spec=prefs.LoadHdd(track,name);
            tool=spec.Tool;jacket=spec.Jacket;game=spec.InstallRoot;
            title.Text=spec.Title;artist.Text=spec.Artist;designer.Text=spec.Designer;option.Text=spec.Option;
            id.Text=spec.Id.ToString(CultureInfo.InvariantCulture);autoOption=DeskPrefs.HddOption(spec.Id);
            difficulty.SelectedIndex=spec.Difficulty;
            level.Text=spec.Level.ToString(CultureInfo.InvariantCulture)+(spec.LevelDecimal==70?"+":"");
            var page=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto,Auto"),RowSpacing=12,
                Margin=new Thickness(22,17)};
            var header=new StackPanel{Spacing=5};
            header.Children.Add(Line("*,Auto",Label("HDD 曲包",21,Mint),Caption("2.50.0    /    99 自制譜")));
            var song=Label(sound.Song??"未载入音频",13,sound.Song==null?Amber:Text);
            ToolTip.SetTip(song,sound.Song);
            header.Children.Add(Line("*,Auto",song,Caption($"Offset  {sound.OffsetMs} ms")));
            page.Children.Add(header);
            var scroll=new ScrollViewer{Content=fields,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Grid.SetRow(scroll,1);page.Children.Add(scroll);
            fields.Children.Add(Line("52,*",Caption("曲名"),title));
            fields.Children.Add(Line("52,*,Auto,*",Caption("曲师"),artist,Caption("谱师"),designer));
            fields.Children.Add(Line("*,*,1.6*,*",Tagged("曲号",id),Tagged("目录名",option),
                Tagged("难度",difficulty),Tagged("等级",level)));
            var resources=new StackPanel{Spacing=5};
            var pickTool=Action("hddPickTool","选工具…");
            var pickImage=Action("hddPickCover","选图片…");var reset=Action("hddAuto","自动");
            var pickGame=Action("hddPickGame","选目录…");
            resources.Children.Add(Line("65,*,Auto",Caption("转换器"),toolName,pickTool));
            resources.Children.Add(Line("65,*,Auto,Auto",Caption("封面"),coverName,reset,pickImage));
            resources.Children.Add(Line("65,*,Auto",Caption("游戏目录"),gameName,pickGame));
            fields.Children.Add(new Border{Child=resources,Background=PanelBlue,CornerRadius=new CornerRadius(7),
                Padding=new Thickness(12,8),Margin=new Thickness(0,5,0,0)});
            fields.Children.Add(new TextBlock{Text="仅导出会存到 data/exports。安装时只新增曲包，遇到冲突会停止。",
                FontSize=12,TextWrapping=TextWrapping.Wrap,Foreground=Soft,LineHeight=18});
            var status=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),RowSpacing=4,MinHeight=44,MaxHeight=78};
            status.Children.Add(activity);
            var logs=new ScrollViewer{Content=message,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Grid.SetRow(logs,1);status.Children.Add(logs);Grid.SetRow(status,2);page.Children.Add(status);
            build.Foreground=Ink;build.Background=Mint;
            var actions=Row(9);actions.Children.Add(back);actions.Children.Add(build);actions.Children.Add(install);
            open.HorizontalAlignment=HorizontalAlignment.Left;
            var footer=Line("*,Auto",open,actions);Grid.SetRow(footer,3);page.Children.Add(footer);
            Content=new Border{Background=Ink,Child=page};
            id.TextChanged+=(_,_)=>{
                if(!Parse(id.Text,out int value)||value<1000||value>9999)return;
                string suggestion=DeskPrefs.HddOption(value);
                if(string.IsNullOrWhiteSpace(option.Text)||option.Text==autoOption)option.Text=suggestion;
                autoOption=suggestion;
            };
            foreach(var box in new[]{title,artist,designer,id,option,level}){
                clips.Add(new FieldClipboard(this,box,box.MaxLength,s=>Report(s,true)));
                box.TextChanged+=(_,_)=>RefreshActions();
            }
            difficulty.SelectionChanged+=(_,_)=>RefreshActions();
            pickTool.Click+=async(_,_)=>await Choose("tool");
            pickImage.Click+=async(_,_)=>await Choose("jacket");
            reset.Click+=(_,_)=>{jacket=null;RefreshFiles();};
            pickGame.Click+=async(_,_)=>await Choose("game");
            back.Click+=(_,_)=>Back();
            build.Click+=async(_,_)=>await Start(false);
            install.Click+=async(_,_)=>await Start(true);
            open.Click+=(_,_)=>{
                if(Result is not {} done)return;
                try{
                    string dir=Path.GetDirectoryName(done.Package)!;
                    if(!Directory.Exists(dir))throw new DirectoryNotFoundException("导出的目录已移动。");
                    Process.Start(new ProcessStartInfo(dir){UseShellExecute=true})?.Dispose();
                }catch(Exception e){Report(e.Message,true);}
            };
            Closing+=(_,e)=>{if(running!=null||selecting){e.Cancel=true;Stop();}};
            Closed+=(_,_)=>retired=true;
            KeyDown+=(_,e)=>{if(e.Key==Key.Escape&&!difficulty.IsDropDownOpen){e.Handled=true;Back();}};
            RefreshFiles();
            if(sound.Song==null)Report("请返回编辑器，在音量面板选择 MP3 或 WAV。",true);
            else if(tool.Length==0)Report("首次使用请指定本机的 PenguinTools.CLI.exe。");
            else Report("封面默认取自歌曲，没有内嵌图片时使用 A Studio 封面。");
        }
        static bool Parse(string? s,out int value)=>int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out value);
        Ship.Options ReadForm(){
            string value=level.Text?.Trim()??"";
            bool plus=value.EndsWith('+');
            if(!Parse(id.Text,out int number)||number is <1000 or >9999)
                throw new InvalidDataException("请填写 1000 到 9999 的四位曲号。");
            if(!Parse(plus?value[..^1]:value,out int lv)||lv is <1 or >15)
                throw new InvalidDataException("等级可填 1 到 15，支持 +，例如 14+。");
            return new(tool,option.Text?.Trim().ToUpperInvariant()??"",number,title.Text?.Trim()??"",
                artist.Text?.Trim()??"",designer.Text?.Trim()??"",difficulty.SelectedIndex,lv,plus?70:0,jacket,null);
        }
        void Report(string line,bool error=false){
            message.Foreground=error?Amber:Soft;message.Text=line;
            ToolTip.SetTip(message,line);
        }
        void RefreshFiles(){
            toolName.Text=tool.Length==0?"选择 "+Ship.ToolName:Path.GetFileName(tool);
            ToolTip.SetTip(toolName,tool);
            coverName.Text=jacket==null?"自动  ·  优先使用歌曲封面":Path.GetFileName(jacket);
            ToolTip.SetTip(coverName,jacket);
            gameName.Text=game??"仅安装时需要，选择含 bin 和 data 的目录";
            ToolTip.SetTip(gameName,game);
            RefreshActions();
        }
        void RefreshActions(){
            bool idle=running==null&&!selecting;
            activity.IsVisible=activity.IsIndeterminate=running!=null;
            fields.IsEnabled=idle;back.IsEnabled=!selecting;
            back.Content=running==null?"返回":"取消";
            open.IsVisible=Result!=null;open.IsEnabled=idle;
            build.IsEnabled=install.IsEnabled=idle&&sound.Song!=null;
            bool reuse=false;
            if(exported!=null)try{reuse=ReadForm()==exported;}catch(InvalidDataException){}
            install.Content=reuse?"安装此包":"导出并安装";
            ToolTip.SetTip(open,Result?.Package);
        }
        void Stop(){
            if(running==null)return;
            running.Cancel();Report("正在取消，请稍候…");
        }
        void Back(){if(running!=null)Stop();else if(!selecting)Close();}
        async Task<bool> Choose(string what){
            if(selecting||running!=null)return false;
            selecting=true;RefreshActions();
            try{
                if(what=="game"){
                    var folders=await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions{
                        Title="选择含 bin 和 data 的 2.50 游戏目录",AllowMultiple=false});
                    if(folders.Count!=1||folders[0].TryGetLocalPath() is not string folder)return false;
                    game=folder;Report("已选游戏目录。安装前会检查分类、曲号和目录名。");
                }else{
                    bool isTool=what=="tool";
                    var files=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{
                        Title=isTool?"选择本机的 "+Ship.ToolName:"选择 PNG 或 JPEG 封面",AllowMultiple=false,
                        FileTypeFilter=[isTool?new FilePickerFileType(Ship.ToolName){Patterns=[Ship.ToolName]}:
                            new FilePickerFileType("PNG / JPEG"){Patterns=["*.png","*.jpg","*.jpeg"]}]
                    });
                    if(files.Count!=1||files[0].TryGetLocalPath() is not string path)return false;
                    if(isTool){
                        if(!string.Equals(Path.GetFileName(path),Ship.ToolName,StringComparison.OrdinalIgnoreCase)||
                            path.StartsWith(@"\\",StringComparison.Ordinal))throw new IOException("请选择本机的 "+Ship.ToolName+"。");
                        var digest=await Task.Run(()=>{
                            using var f=File.OpenRead(path);
                            if(f.Length is <1024 or >536870912)throw new IOException("工具文件大小异常。");
                            return Convert.ToHexString(SHA256.HashData(f));
                        });
                        tool=path;toolHash=digest;
                        Report(digest==Ship.KnownTool?"已选用验证过的转换工具。":"此版本尚未验证。仅本次窗口使用所选工具。",digest!=Ship.KnownTool);
                    }else{jacket=path;Report("已选择本地封面，点击「自动」可恢复。");}
                }
                return true;
            }catch(Exception e){Report(e.Message,true);return false;}
            finally{selecting=false;RefreshFiles();}
        }
        async Task Start(bool writeGame){
            if(running!=null||selecting||retired)return;
            try{
                if(clips.Any(c=>c.Reading||c.NeedsInput))throw new InvalidDataException("请等粘贴完成或重新输入后再导出。");
                if(sound.Song==null)throw new InvalidDataException("请先在音量面板选择工程音频。");
                var form=ReadForm();
                if(writeGame&&string.IsNullOrWhiteSpace(game)&&!await Choose("game"))return;
                if(retired)return;
                var spec=form with{InstallRoot=writeGame?game:null};
                using var job=new CancellationTokenSource();
                running=job;RefreshActions();
                var progress=new Progress<string>(s=>{
                    if(running==job&&!job.IsCancellationRequested)Report(s);
                });
                Ship.Built result;
                if(writeGame&&Result is {} saved&&form==exported){
                    Report("检查曲库并核对刚才导出的曲包…");
                    result=await Task.Run(()=>Ship.Install(saved,spec,job.Token,progress));
                }else{
                    Report("正在检查工程和转换工具…");
                    result=await Task.Run(()=>Ship.Build(spec,toolHash,chart,sound,exports,progress,job.Token));
                }
                Result=result;exported=form;
                string info=result.InstallError!=null?"本地导出成功，未安装。"+result.InstallError:
                    (result.Installed==null?"已导出":"已安装")+$"  ·  {form.Option}  ·  {result.Total} 判定  ·  {result.Cover}";
                try{prefs.SaveHdd(track,form with{InstallRoot=game});}
                catch(Exception e){Report(info+"  本机设置未保存。"+e.Message,true);return;}
                Report(info,result.InstallError!=null);
                if(result.InstallError==null)message.Foreground=Mint;
            }catch(OperationCanceledException){Report("本次操作已取消。");}
            catch(Exception e){Report(e.Message,true);}
            finally{running=null;RefreshActions();}
        }
    }
}
