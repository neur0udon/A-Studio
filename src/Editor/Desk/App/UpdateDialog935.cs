using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using UpdateKit=AStudio.ManualUpdate935;

namespace AStudio;

internal sealed partial class DeskPrefs
{
    const string Source935="update-source.json";
    internal string? LoadUpdateSource935(){
        lock(gate){
            string file=Path.Combine(root,Source935);
            LabFiles.GuardFile(file);
            if(!File.Exists(file))return null;
            using var pin=Preferences.DeskPin(file);
            if(pin.Length is <=0 or >32768)return null;
            string? folder=JsonSerializer.Deserialize<string>(Preferences.DeskRead(pin));
            return folder!=null&&(folder==UpdateKit.Online||Path.IsPathFullyQualified(folder))?folder:null;
        }
    }
    internal void SaveUpdateSource935(string folder){
        lock(gate){
            if(ReadOnly)throw new IOException("设置为只读。");
            var bytes=JsonSerializer.SerializeToUtf8Bytes(folder);
            if(bytes.Length>32768||folder!=UpdateKit.Online&&!Path.IsPathFullyQualified(folder))throw new IOException("更新路径无法保存。");
            var dest=Path.Combine(root,Source935);
            var temp=Path.Combine(root,$"pending-update-{Guid.NewGuid():N}.json");
            LabFiles.GuardFile(dest);LabFiles.GuardFile(temp);
            if(File.Exists(dest)){
                using var old=Preferences.DeskPin(dest);
                if(old.Length==bytes.Length&&Preferences.DeskRead(old).AsSpan().SequenceEqual(bytes))return;
            }
            bool owned=false;
            try{
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    owned=true;LabFiles.CheckHandle(f);f.Write(bytes);f.Flush(true);
                }
                using var check=Preferences.DeskPin(temp,true);
                if(!Preferences.DeskRead(check).AsSpan().SequenceEqual(bytes))throw new IOException("更新路径回读失败。");
                File.Move(temp,dest,true);
                owned=false;
            }finally{if(owned)File.Delete(temp);}
        }
    }
}

internal sealed partial class DesktopWindow
{
    async void ShowUpdates935(){
        if(modal||closed)return;
        if(session.Router.Captured||session.Router.Control.Pattern!=null){
            Update("请先结束当前手势或预览，再检查更新。",true);return;
        }
        modal=true;
        try{
            var dialog=new UpdateDialog935(prefs);
            await dialog.ShowDialog(this);
        }catch(Exception ex){session.Error(ex);}
        finally{modal=false;if(!closed){Redraw();FocusEditor();}}
    }

    internal sealed class UpdateDialog935:Window
    {
        readonly DeskPrefs prefs;
        readonly string root=UpdateKit.AppRoot;
        readonly TextBlock location=Label("",13,Soft),headline=Label("",18,Mint),summary=Label("",13),detail=Label("",13,Soft);
        readonly Button online=Key935("updateOnline","GitHub"),choose=Key935("updateFolder","选更新目录…"),zip=Key935("updateZip","选文件…"),
            retry=Key935("updateCheck","重新检查"),install=Key935("updateInstall","安装新版"),
            show=Key935("updateOpen","打开新版目录"),back=Key935("updateBack","返回");
        readonly ProgressBar progress=new(){IsIndeterminate=true,Height=3,Foreground=Mint,IsVisible=false};
        string folder;
        string? installed,lastSource;
        UpdateKit.Package? candidate;
        CancellationTokenSource? work;
        bool picking,leaving;
        static Button Key935(string id,string title)=>new(){
            Name=id,Content=title,FontSize=13,Height=34,MinHeight=26,CornerRadius=new CornerRadius(5),
            Foreground=Text,Background=ButtonBlue,Padding=new Thickness(13,2),
            HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center
        };
        internal UpdateDialog935(DeskPrefs preferences){
            prefs=preferences;
            string? known;
            try{known=prefs.LoadUpdateSource935();}catch(Exception){known=null;}
            folder=known??UpdateKit.Online;
            Title="手动更新  ·  "+DeskIdentity.Name;Background=Ink;Foreground=Text;FontFamily=EditorFonts.Family;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;Width=638;Height=414;MinWidth=510;MinHeight=340;
            var page=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto,Auto"),RowSpacing=12,Margin=new Thickness(22,18)};
            var top=new DockPanel();
            var now=Label("当前版本   "+DeskIdentity.Name,13,Soft);
            DockPanel.SetDock(now,Dock.Right);top.Children.Add(now);top.Children.Add(Label("手动更新",21,Mint));
            page.Children.Add(top);
            var fields=new StackPanel{Spacing=11};
            var card=new StackPanel{Spacing=8};
            headline.Name="updateStatus";summary.Name="updateSummary";location.Name="updateSource";
            foreach(var label in new[]{summary,detail}){
                label.TextWrapping=TextWrapping.Wrap;label.TextTrimming=TextTrimming.None;label.LineHeight=20;
            }
            card.Children.Add(headline);card.Children.Add(summary);card.Children.Add(detail);
            fields.Children.Add(new Border{Background=PanelBlue,CornerRadius=new CornerRadius(8),Padding=new Thickness(16,13),Child=card});
            fields.Children.Add(location);
            var commands=Row(8);
            commands.Children.Add(online);commands.Children.Add(choose);commands.Children.Add(zip);commands.Children.Add(retry);
            fields.Children.Add(commands);
            var help=Label("点「检查更新」时才联网查版本。确认安装后才下载，不上传工程。也可选本地目录或 ZIP。",12,Soft);
            help.TextWrapping=TextWrapping.Wrap;fields.Children.Add(help);
            var scroll=new ScrollViewer{Content=fields,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
            Grid.SetRow(scroll,1);page.Children.Add(scroll);
            Grid.SetRow(progress,2);page.Children.Add(progress);
            var actions=Row(9);actions.HorizontalAlignment=HorizontalAlignment.Right;
            foreach(var button in new[]{install,show}){
                button.Foreground=Ink;button.Background=Mint;button.FontWeight=FontWeight.SemiBold;
            }
            actions.Children.Add(back);actions.Children.Add(install);actions.Children.Add(show);
            Grid.SetRow(actions,3);page.Children.Add(actions);
            Content=page;
            choose.Click+=async(_,_)=>await Pick(true);
            zip.Click+=async(_,_)=>await Pick(false);
            online.Click+=async(_,_)=>await Check(UpdateKit.Online,true);
            retry.Click+=async(_,_)=>await Check(lastSource??folder,true);
            install.Click+=async(_,_)=>await Apply();
            show.Click+=(_,_)=>{
                if(installed==null)return;
                try{Process.Start(new ProcessStartInfo(installed){UseShellExecute=true})?.Dispose();}
                catch(Exception e){Report("无法打开文件夹",installed,e.Message,true);}
            };
            back.Click+=(_,_)=>Close();
            KeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
            Closing+=(_,e)=>{
                if(picking){e.Cancel=true;return;}
                if(work!=null){e.Cancel=true;leaving=true;work.Cancel();back.IsEnabled=false;}
            };
            Display(folder);RefreshButtons();
            Opened+=async(_,_)=>await Check(folder,false);
        }
        void Report(string title,string info,string note,bool error=false){
            headline.Text=title;headline.Foreground=error?Amber:Mint;summary.Text=info;detail.Text=note;
        }
        void Display(string source){
            location.Text=source==UpdateKit.Online?"更新来源   GitHub  ·  speedLucky/A-Studio":source;ToolTip.SetTip(location,source);
        }
        void RefreshButtons(){
            bool busy=work!=null||picking;
            online.IsEnabled=choose.IsEnabled=zip.IsEnabled=retry.IsEnabled=!busy;
            install.IsVisible=candidate!=null&&installed==null;install.IsEnabled=!busy;
            show.IsVisible=installed!=null;
            progress.IsVisible=work!=null;
            back.IsEnabled=!picking&&!leaving;back.Content=work!=null?"取消":"返回";
        }
        async Task Pick(bool directory){
            if(work!=null||picking)return;
            picking=true;RefreshButtons();
            string? selected=null;
            try{
                if(directory){
                    var locations=await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions{
                        Title="选择包含 latest.json 的更新目录",AllowMultiple=false});
                    if(locations.Count==1)selected=locations[0].TryGetLocalPath();
                }else{
                    var files=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{
                        Title="选择纯净 ZIP 或 latest.json",AllowMultiple=false,
                        FileTypeFilter=[new FilePickerFileType("A Studio 更新包"){Patterns=["*.zip","latest.json"]}]});
                    if(files.Count==1)selected=files[0].TryGetLocalPath();
                }
            }catch(Exception ex){candidate=null;Report("无法打开选择器",ex.Message,"请重新选择。",true);}
            finally{picking=false;RefreshButtons();}
            if(selected!=null)await Check(selected,true);
        }
        void Finish(){
            work?.Dispose();work=null;RefreshButtons();
            if(leaving)Close();
        }
        async Task Check(string source,bool remember){
            if(work!=null||picking)return;
            var token=(work=new CancellationTokenSource()).Token;
            lastSource=source;candidate=null;installed=null;Display(source);RefreshButtons();
            Report("正在检查更新","读取版本信息…","当前工程不会被改动。");
            try{
                var pkg=await Task.Run(()=>UpdateKit.Inspect(source,token),token).WaitAsync(token);
                token.ThrowIfCancellationRequested();
                string extra="";
                string feed=source==UpdateKit.Online?source:Path.GetDirectoryName(pkg.ZipPath)!;
                if(pkg.FromManifest&&remember){
                    folder=feed;
                    try{prefs.SaveUpdateSource935(folder);}
                    catch(Exception){extra=" 更新来源仅本次有效。";}
                }
                Display(pkg.FromManifest?feed:pkg.ZipPath);
                install.Content=source==UpdateKit.Online?"下载并安装":"安装新版";
                if(pkg.Version<=UpdateKit.Current){
                    Report(pkg.Version==UpdateKit.Current?"已是最新版本":"当前版本比更新包新",
                        $"所选来源提供 {pkg.DisplayVersion}，无需安装。","下次点「检查更新」会再次检查此来源。"+extra);
                }else{
                    candidate=pkg;
                    Report($"发现新版本   {pkg.DisplayVersion}     ·     {pkg.Size/1048576d:0.0} MB",
                        "安装到 "+UpdateKit.Destination(root,pkg),
                        "保留旧版和本机稿件，带上键位、音量等偏好。请先用 F8 导出仅留本机的工程。"+
                        (pkg.FromManifest?"":" 所选 ZIP 没有配套清单，请确认文件来源。")+extra);
                }
            }catch(OperationCanceledException){}
            catch(Exception e)when(e is DirectoryNotFoundException or FileNotFoundException){
                Report("请选择更新来源","未找到更新清单，可选择更新目录或直接选择纯净 ZIP。","选好目录后，下次检查会自动使用它。");
            }catch(Exception e){Report("未能检查更新",Reason(e),"可重新选择文件或更新目录。",true);}
            finally{Finish();}
        }
        static string Reason(Exception e)=>e is FileNotFoundException or DirectoryNotFoundException
            ?"更新文件不完整，请将清单与对应 ZIP 放在同一目录。":e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException
            ?"无法识别更新清单或包内构建信息。":e.Message;
        async Task Apply(){
            if(work!=null||picking||candidate is not {} pkg||installed!=null)return;
            var token=(work=new CancellationTokenSource()).Token;
            RefreshButtons();
            Report(lastSource==UpdateKit.Online?"正在下载并校验":"正在校验并安装",pkg.DisplayVersion,"完成前不会切换版本。");
            try{
                installed=await Task.Run(()=>UpdateKit.Install(pkg,root,UpdateKit.Current,token),token);
                Report("新版已就绪","请保存并关闭旧版，在新版目录运行 A Studio.exe，再选择原来的 .astudio。",installed);
            }catch(OperationCanceledException){}
            catch(Exception ex){candidate=null;Report("更新未完成",Reason(ex),"旧版和原谱均已保留。请重新检查更新源。",true);}
            finally{Finish();}
        }
    }
}
