using System.Globalization;

namespace AStudio;

internal sealed partial class MargreteBinary {
    internal static bool Empty81(byte[] raw)=>IsBinary(raw)&&new MargreteBinary(raw,true).dataSize==0;
}

internal sealed partial class Document {
    readonly bool canonicalStart81;
    internal M11.Timing SourceTiming81=>clock;

    // The browse reader requires a note. Read the immutable metadata and tempo
    // events of a zero-row snapshot directly, without inventing a sentinel row.
    static (M11.Timing Time,string Song,string Difficulty) ReadEmpty81(byte[] raw){
        var doc=Chuni.Core.Binary.MgxcLayout.Inspect(raw);
        doc.ValidateBindings();
        if(doc.Marker!=4||doc.Notes.Count!=0||doc.Masks.Count!=0||!doc.MatchesRebuild(raw))
            throw new InvalidDataException("空谱的 MGXC 结构或记录不一致。");
        string Field(string tag){
            var a=doc.Metadata.FirstOrDefault(x=>x.Tag==tag)?.Field;
            if(a==null)return "";
            return a.Type==4?new System.Text.UTF8Encoding(false,true).GetString(a.Extra.Span).TrimEnd('\0'):
                a.Integer?.ToString(CultureInfo.InvariantCulture)??"";
        }
        var tempos=doc.Events.Where(e=>e.Tag=="bpm ")
            .Select(e=>new M11.Tempo(e.Values[0].Integer!.Value,e.Values[1].Real!.Value)).ToList();
        if(tempos.Count==0&&doc.Metadata.FirstOrDefault(x=>x.Tag=="mbpm")?.Field.Real is double main)
            tempos.Add(new(0,main));
        // Match the native reader for a missing initial signature, duplicate
        // events and files whose beat events are not in chronological order.
        var meters=new SortedDictionary<long,M11.Meter>{{0,new(0,4,4)}};
        foreach(var e in doc.Events.Where(e=>e.Tag=="beat")){
            long bar=e.Values[0].Integer!.Value,top=e.Values[1].Integer!.Value,bottom=e.Values[2].Integer!.Value;
            if(bar<0||top is <1 or >4096||bottom is <1 or >64)
                throw new InvalidDataException("空谱的拍号或小节超出范围。");
            meters[bar]=new(bar,(int)top,(int)bottom);
        }
        var time=new M11.Timing(meters.Values,tempos);
        return(time,Field("sgid"),Field("diff"));
    }
}
