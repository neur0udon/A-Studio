namespace AStudio;

// A V1 journal carries the original digest, not its bytes. A custom track
// needs a same-stem origin for independent recovery on another workbench.
internal static partial class DeskExports
{
    internal static string OriginPath(string chart)=>Path.ChangeExtension(chart,".origin");
    static FileStream? HoldOrigin(string chart,Document doc,string track,bool publish){
        if(!DeskSeeds.IsCopy(track))return null;
        string output=OriginPath(chart);
        byte[] source=DeskSeeds.Open(track);
        Require(doc.SourceHash==LabFiles.Digest(source),"找不到匹配的起始副本");
        if(publish){
            string pending=output+".part";
            using(var write=Open(pending,create:true)){
                write.Write(source);write.Flush(true);
            }
            using var staged=Open(pending,staging:true);
            Require(Read(staged).AsSpan().SequenceEqual(source),"起始副本暂存不完整");
            File.Move(pending,output,false);
        }
        var pin=Open(output);
        try{
            Require(Read(pin).AsSpan().SequenceEqual(source),"起始副本回读不符");
            return pin;
        }catch{pin.Dispose();throw;}
    }
}
