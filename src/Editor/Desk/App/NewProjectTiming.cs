using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AStudio;

internal sealed partial class DesktopWindow
{
    internal sealed partial class LibraryDialog
    {
        sealed record MeasuredSong(DeskAudio.Clip Clip,string Hash,TempoDetector.Estimate? Timing);
        static readonly SemaphoreSlim decoder=new(1,1);
        readonly Grid timingRow=new(){ColumnDefinitions=new ColumnDefinitions("*,*"),ColumnSpacing=14};
        readonly TextBox newBpm=Field("BPM"),newOffset=Field("毫秒");
        readonly Button halve=Command("÷2"),twice=Command("×2");
        readonly FieldClipboard bpmIO,offsetIO;
        CancellationTokenSource? measurement;
        Task measuring=Task.CompletedTask;
        MeasuredSong? measured;
        string? audioError;
        bool writingTiming,editedBpm,editedOffset;
        bool NewSheet=>creating&&!Imported;

        void AddTimingFields(StackPanel right)
        {
            var bpm=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto,Auto"),ColumnSpacing=4};
            halve.Padding=twice.Padding=new Thickness(6,2);
            halve.Width=twice.Width=34;
            Cell(bpm,newBpm);Cell(bpm,halve,0,1);Cell(bpm,twice,0,2);
            Cell(timingRow,new StackPanel{Spacing=6,Children={Line("BPM",13,Text),bpm}});
            Cell(timingRow,new StackPanel{Spacing=6,Children={Line("Offset (ms)",13,Text),newOffset}},0,1);
            right.Children.Add(timingRow);
            ToolTip.SetTip(halve,"BPM 减半");
            ToolTip.SetTip(twice,"BPM 加倍");
            ToolTip.SetTip(newBpm,"同时设置基准 BPM 和开头的物件速度");
            ToolTip.SetTip(newOffset,"谱面时间 = 音乐时间 + Offset。首拍在 38 ms 时填 -38。");
            halve.Click+=(_,_)=>ScaleBpm(.5);
            twice.Click+=(_,_)=>ScaleBpm(2);
            foreach(var box in new[]{newBpm,newOffset})
                box.PropertyChanged+=(_,e)=>{
                    if(e.Property!=TextBox.TextProperty||writingTiming||!NewSheet)return;
                    if(box==newBpm)editedBpm=true;else editedOffset=true;
                    problem=null;Edited();
                };
        }
        void ScaleBpm(double factor)
        {
            if(!NewSheet||!timingRow.IsEnabled)return;
            try{
                double value=TempoText81.ReadBase813(newBpm.Text??"",0)*factor;
                var text=value.ToString("R",CultureInfo.InvariantCulture);
                TempoText81.ReadBase813(text,0);
                newBpm.Text=text;
            }catch(InvalidDataException ex){Message(ex.Message,true);}
        }
        string? ReadTiming(out double bpm,out int offset)
        {
            bpm=0;offset=0;
            try{bpm=TempoText81.ReadBase813(newBpm.Text??"",0);}
            catch(InvalidDataException ex){return ex.Message;}
            string ms=newOffset.Text??"";
            if(ms.Contains('\0')||!int.TryParse(ms,NumberStyles.Integer,CultureInfo.InvariantCulture,out offset)||
                offset is < -3600000 or > 3600000)
                return "Offset 请填 -3600000 到 3600000 之间的整数，单位为毫秒。";
            return null;
        }
        void SuggestTiming(double bpm,int offset)
        {
            writingTiming=true;
            try{
                if(!editedBpm&&!bpmIO.NeedsInput){
                    newBpm.Text=bpm.ToString("R",CultureInfo.InvariantCulture);
                    bpmIO.ClearHistory();
                }
                if(!editedOffset&&!offsetIO.NeedsInput){
                    newOffset.Text=offset.ToString(CultureInfo.InvariantCulture);
                    offsetIO.ClearHistory();
                }
            }finally{writingTiming=false;}
        }
        void CancelMeasurement()
        {
            var pending=measurement;
            measurement=null;measuring=Task.CompletedTask;
            measured=null;audioError=null;
            pending?.Cancel();
        }
        void ResetTiming()
        {
            CancelMeasurement();
            editedBpm=editedOffset=false;
            bpmIO.Invalidate(true);offsetIO.Invalidate(true);
            SuggestTiming(120,0);
        }
        void Measure(string file)
        {
            var request=new CancellationTokenSource();
            measurement=request;
            measuring=AnalyzeAsync(file,request);
        }
        static MeasuredSong Analyze(string file,CancellationToken token)
        {
            // Replacing an in-flight selection must not queue up decoded songs.
            decoder.Wait(token);
            try{
                var (clip,hash)=ProjectSound813.InspectLocal(file,full=>DeskAudio.DecodeLocal(full,token),token);
                var timing=TempoDetector.Detect(clip,token);
                return new(clip,hash,timing);
            }finally{decoder.Release();}
        }
        async Task AnalyzeAsync(string file,CancellationTokenSource request)
        {
            var token=request.Token;
            try{
                var result=await Task.Run(()=>Analyze(file,token),token);
                if(measurement!=request||retired||!NewSheet||file!=path)return;
                measured=result;
                if(result.Timing is {} timing)SuggestTiming(timing.Bpm,timing.OffsetMs);
            }catch(OperationCanceledException)when(token.IsCancellationRequested){}
            catch(Exception ex)when(ex is not OutOfMemoryException){
                if(measurement==request)audioError=ex.Message;
            }finally{
                if(measurement==request){measurement=null;Edited();}
                request.Dispose();
            }
        }
        string TimingStatus()
        {
            if(path==null)return "";
            if(measurement!=null)return "正在测算 BPM 和 Offset…";
            if(audioError!=null)return "音频读取失败";
            if(measured?.Timing is not {} t)return "未识别稳定节拍，可手动填写";
            if(!editedBpm&&!editedOffset)return "已估算 BPM 和 Offset";
            return FormattableString.Invariant($"估算 {t.Bpm} BPM  ·  {t.OffsetMs} ms");
        }
    }
}
