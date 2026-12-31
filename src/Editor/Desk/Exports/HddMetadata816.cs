using static System.Buffers.Binary.BinaryPrimitives;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace AStudio;

internal static partial class HddExport816
{
    static readonly string[] SlotNames816=["Basic","Advanced","Expert","Master","Ultima","WorldsEnd"];
    static string SlotLabel816(int i)=>i==5?"WORLD'S END":SlotNames816[i].ToUpperInvariant();

    // Check one directory at a time. Never descend into an unexpected directory or read a path from XML.
    static void CheckEntries816(string directory,bool folders,params string[] names){
        var missing=new HashSet<string>(names,StringComparer.Ordinal);
        foreach(var item in new DirectoryInfo(directory).EnumerateFileSystemInfos()){
            if(!missing.Remove(item.Name)||item.Attributes.HasFlag(FileAttributes.ReparsePoint)||
                item.Attributes.HasFlag(FileAttributes.Directory)!=folders)
                throw new InvalidDataException($"自制谱包中出现意外文件、目录或链接「{item.Name}」。");
        }
        if(missing.Count!=0)throw new InvalidDataException($"自制谱包缺少 {string.Join("、",missing)}。");
    }

    static (string Music,string Cue) MetadataFolders816(string package,Options spec){
        if(spec.Id is <1000 or >9999||spec.Difficulty is <0 or >3||spec.Level<=0||spec.LevelDecimal is not (0 or 70))
            throw new InvalidDataException("自制谱曲号、难度或等级不符合导出范围。");
        if(!Path.IsPathFullyQualified(package)||spec.Option.Length!=4||
            Path.GetFileName(Path.TrimEndingDirectorySeparator(package))!=spec.Option||
            File.GetAttributes(package).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("自制谱包目录与 Option 名称不一致或目录为链接。");
        CheckEntries816(package,true,"music","cueFile");
        string music=Path.Combine(package,"music"),cue=Path.Combine(package,"cueFile");
        CheckEntries816(music,true,$"music{spec.Id}");
        CheckEntries816(cue,true,$"cueFile{spec.Id:D6}");
        return (Path.Combine(music,$"music{spec.Id}"),Path.Combine(cue,$"cueFile{spec.Id:D6}"));
    }

    internal static void WriteMetadata(string package,Options spec){
        var (music,cue)=MetadataFolders816(package,spec);
        int id=spec.Id;
        string key=$"music{id}";
        CheckEntries816(music,false,$"{id}_{spec.Difficulty:D2}.c2s",$"CHU_UI_Jacket_{id}.dds");
        CheckEntries816(cue,false,key+".acb",key+".awb");
        static XElement Reference(string name,int number,string? text,string? data=null)=>
            new(name,new XElement("id",number),new XElement("str",text),new XElement("data",data));
        static XElement Asset(string name,string file)=>new(name,new XElement("path",file));
        XElement Slot(int i){
            bool active=i==spec.Difficulty;
            return new XElement("MusicFumenData",Reference("type",i,SlotNames816[i],SlotLabel816(i)),
                new XElement("enable",active),Asset("file",$"{id}_{i:D2}.c2s"),
                new XElement("level",active?spec.Level:0),new XElement("levelDecimal",active?spec.LevelDecimal:0),
                new XElement("notesDesigner",active?spec.Designer:null),new XElement("defaultBpm",0));
        }
        // 2.50.0 already owns release 99 and the global sort table. Only the two local records belong here.
        var song=new XElement("MusicData",new XElement("dataName",key),
            Reference("releaseTagName",99,"自制譜"),Reference("netOpenName",2600,"v2_30 00_0"),
            new XElement("disableFlag",false),new XElement("exType",0),Reference("name",id,spec.Title),
            new XElement("sortName",$"CUSTOM_{id}"),Reference("artistName",-1,spec.Artist),
            new XElement("genreNames",new XElement("list",Reference("StringID",9,"ゲキマイ"))),
            Reference("worksName",-1,"Invalid"),Reference("labelName",-1,"Invalid"),
            Asset("jaketFile",$"CHU_UI_Jacket_{id}.dds"),new XElement("firstLock",false),
            new XElement("enableUltima",false),new XElement("isGiftMusic",false),
            new XElement("releaseDate",DateTime.Today.ToString("yyyyMMdd",CultureInfo.InvariantCulture)),
            new XElement("priority",0),Reference("cueFileName",id,key),Reference("worldsEndTagName",-1,null),
            new XElement("starDifType",0),Reference("stageName",8,"CHUNITHM NEW"),
            new XElement("fumens",Enumerable.Range(0,6).Select(Slot)));
        var sound=new XElement("CueFileData",
            new XAttribute(XNamespace.Xmlns+"xsi","http://www.w3.org/2001/XMLSchema-instance"),
            new XAttribute(XNamespace.Xmlns+"xsd","http://www.w3.org/2001/XMLSchema"),
            new XElement("dataName",$"cueFile{id:D6}"),Reference("name",id,key,""),
            Asset("acbFile",key+".acb"),Asset("awbFile",key+".awb"));
        static void Save(string path,XElement root){
            using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            using(var writer=XmlWriter.Create(stream,new XmlWriterSettings{
                Encoding=new UTF8Encoding(false,true),Indent=true,NewLineChars="\r\n",NewLineHandling=NewLineHandling.Entitize
            }))root.Save(writer);
            stream.Flush(true);
        }
        Save(Path.Combine(music,"Music.xml"),song);
        Save(Path.Combine(cue,"CueFile.xml"),sound);
    }

    static void CheckMetadata816(Stream stream,string file,Options spec){
        using var reader=XmlReader.Create(stream,new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=65536
        });
        var root=XElement.Load(reader);
        XElement Child(XElement parent,string name){
            var matches=parent.Elements(name).Take(2).ToArray();
            if(matches.Length!=1)throw new InvalidDataException($"{file} 的 {parent.Name}/{name} 缺失或重复。");
            return matches[0];
        }
        void Match(XElement parent,string path,string expected){
            var node=parent;
            foreach(var name in path.Split('/'))node=Child(node,name);
            if(node.HasElements||node.Value!=expected)
                throw new InvalidDataException($"{file} 的 {parent.Name}/{path} 与导出信息不一致。");
        }
        string id=spec.Id.ToString(CultureInfo.InvariantCulture),key="music"+id;
        bool isCue=file=="CueFile.xml";
        if(root.Name!=(isCue?"CueFileData":"MusicData"))throw new InvalidDataException($"{file} 根节点错误。");
        Match(root,"name/id",id);
        Match(root,"name/str",isCue?key:spec.Title);
        if(isCue){
            Match(root,"dataName",$"cueFile{spec.Id:D6}");
            Match(root,"acbFile/path",key+".acb");
            Match(root,"awbFile/path",key+".awb");
            return;
        }
        Match(root,"dataName",key);
        Match(root,"cueFileName/id",id);
        Match(root,"cueFileName/str",key);
        Match(root,"jaketFile/path",$"CHU_UI_Jacket_{id}.dds");
        Match(root,"releaseTagName/id","99");
        Match(root,"releaseTagName/str","自制譜");
        Match(root,"netOpenName/id","2600");
        Match(root,"artistName/str",spec.Artist);
        Match(root,"genreNames/list/StringID/id","9");
        Match(root,"genreNames/list/StringID/str","ゲキマイ");
        Match(root,"stageName/id","8");
        Match(root,"stageName/str","CHUNITHM NEW");
        Match(root,"disableFlag","false");
        Match(root,"exType","0");
        Match(root,"firstLock","false");
        Match(root,"enableUltima","false");
        var slots=Child(root,"fumens").Elements().ToArray();
        if(slots.Length!=6||slots.Any(s=>s.Name!="MusicFumenData"))
            throw new InvalidDataException("Music.xml 必须包含六个难度槽。");
        for(int i=0;i<slots.Length;i++){
            bool enabled=i==spec.Difficulty;
            XElement slot=slots[i];
            Match(slot,"type/id",i.ToString(CultureInfo.InvariantCulture));
            Match(slot,"type/str",SlotNames816[i]);
            Match(slot,"type/data",SlotLabel816(i));
            Match(slot,"enable",enabled?"true":"false");
            Match(slot,"file/path",$"{id}_{i:D2}.c2s");
            Match(slot,"level",enabled?spec.Level.ToString(CultureInfo.InvariantCulture):"0");
            Match(slot,"levelDecimal",enabled?spec.LevelDecimal.ToString(CultureInfo.InvariantCulture):"0");
            Match(slot,"notesDesigner",enabled?spec.Designer:"");
            Match(slot,"defaultBpm","0");
        }
    }

    internal static int CheckChart(string file,int difficulty){
        using var stream=File.OpenRead(file);
        return CheckChart816(stream,difficulty);
    }

    static int CheckChart816(Stream stream,int difficulty){
        using var reader=new StreamReader(stream,new UTF8Encoding(false,true),false,4096,true);
        if(reader.ReadLine()?.TrimStart('\uFEFF')!="VERSION\t1.15.00\t1.15.00")
            throw new InvalidDataException("C2S 文件头错误，预期为 VERSION 1.15.00。");
        string[] kinds=["T_JUDGE_TAP","T_JUDGE_HLD","T_JUDGE_SLD","T_JUDGE_AIR","T_JUDGE_FLK","T_JUDGE_ALL"];
        var counts=new Dictionary<string,int>(StringComparer.Ordinal);
        string[] fields=["MUSIC","SEQUENCEID","DIFFICULT","RESOLUTION","BPM_DEF","MET_DEF"];
        var headers=new Dictionary<string,string>(StringComparer.Ordinal);
        int number=1;
        bool notes=false;
        while(reader.ReadLine() is { } line){
            number++;
            if(line.Length==0||line.StartsWith("//",StringComparison.Ordinal))continue;
            int tab=line.IndexOf('\t');
            string key=tab<0?line:line[..tab];
            if(key.StartsWith("T_JUDGE_",StringComparison.Ordinal)){
                if(!kinds.Contains(key)||tab<0||!int.TryParse(line.AsSpan(tab+1),NumberStyles.None,CultureInfo.InvariantCulture,out int value)||
                    !counts.TryAdd(key,value))
                    throw new InvalidDataException($"C2S 第 {number} 行判定统计 {key} 无效或重复。");
            }else if(counts.Count>0||key=="VERSION"){
                throw new InvalidDataException($"C2S 第 {number} 行出现额外的谱面数据或重复文件头。");
            }else if(fields.Contains(key)){
                if(tab<0||!headers.TryAdd(key,line[(tab+1)..]))
                    throw new InvalidDataException($"C2S 第 {number} 行表头 {key} 无效或重复。");
            }else if(key.Length==3&&key is not ("BPM" or "MET")&&line.AsSpan().Count('\t')>=4)notes=true;
        }
        foreach(string key in fields)
            if(!headers.TryGetValue(key,out var field)||string.IsNullOrWhiteSpace(field))
                throw new InvalidDataException($"C2S 缺少表头 {key}。");
        if(headers["MUSIC"]!="0"||headers["SEQUENCEID"]!="0")
            throw new InvalidDataException("普通自制谱的 C2S 表头 MUSIC 和 SEQUENCEID 应为 0，曲号由 Music.xml 提供。");
        static bool PositiveInt(string text)=>int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out int n)&&n>0;
        var meter=headers["MET_DEF"].Split('\t');
        if(!PositiveInt(headers["RESOLUTION"])||meter.Length!=2||!meter.All(PositiveInt)||
            !decimal.TryParse(headers["BPM_DEF"].Split('\t')[0],NumberStyles.Float,CultureInfo.InvariantCulture,out var bpm)||bpm<=0)
            throw new InvalidDataException("C2S 的 RESOLUTION、MET_DEF 或 BPM_DEF 表头无效。");
        if(difficulty is <0 or >3||headers["DIFFICULT"]!=difficulty.ToString("D2",CultureInfo.InvariantCulture))
            throw new InvalidDataException($"C2S 难度 DIFFICULT 为 {headers["DIFFICULT"]}，预期 {difficulty:D2}。");
        if(!notes)throw new InvalidDataException("C2S 未发现音符行，请检查转换器是否支持这张谱面。");
        foreach(string kind in kinds)
            if(!counts.ContainsKey(kind))throw new InvalidDataException($"C2S 缺少判定统计 {kind}。");
        int total=counts["T_JUDGE_ALL"];
        long sum=kinds.Take(5).Sum(k=>(long)counts[k]);
        if(total<=0||sum!=total)
            throw new InvalidDataException($"C2S 五类判定合计 {sum}，T_JUDGE_ALL 为 {total}，总数须为正且相等。");
        return total;
    }

    static bool CheckWaveBank816(Stream stream,ReadOnlySpan<byte> head){
        if(!head[..4].SequenceEqual("AFS2"u8))return false;
        int width=head[5],idWidth=head[6];
        uint count=ReadUInt32LittleEndian(head[8..]);
        if(count==0||width is not (2 or 4)||idWidth is not (2 or 4))return false;
        // AFS2 stores one extra offset after the last entry. It must point to the end of the bank.
        long last=16L+(long)count*(width+idWidth);
        if(last+width>=stream.Length)return false;
        stream.Position=last;
        Span<byte> end=stackalloc byte[4];
        stream.ReadExactly(end[..width]);
        return (width==4?ReadUInt32LittleEndian(end):ReadUInt16LittleEndian(end))==stream.Length;
    }

    static void CheckAsset816(Stream stream,string file){
        Span<byte> head=stackalloc byte[128];
        if(stream.Length<head.Length)throw new InvalidDataException($"{file} 文件过短。");
        stream.ReadExactly(head);
        bool valid=Path.GetExtension(file) switch{
            ".acb"=>head[..4].SequenceEqual("@UTF"u8)&&ReadUInt32BigEndian(head[4..])==stream.Length-8,
            ".awb"=>CheckWaveBank816(stream,head),
            ".dds"=>head[..4].SequenceEqual("DDS "u8)&&ReadUInt32LittleEndian(head[4..])==124&&
                ReadUInt32LittleEndian(head[12..])==300&&ReadUInt32LittleEndian(head[16..])==300&&
                head[84..88].SequenceEqual("DXT1"u8)&&stream.Length==128+75*75*8,
            _=>false
        };
        if(!valid)throw new InvalidDataException($"{file} 文件头或长度不符合自制谱包格式。");
    }

    internal static IReadOnlyDictionary<string,string> ValidatePackage(string package,Options spec,int expectedTotal){
        var (music,cue)=MetadataFolders816(package,spec);
        string chart=$"{spec.Id}_{spec.Difficulty:D2}.c2s",jacket=$"CHU_UI_Jacket_{spec.Id}.dds";
        string acb=$"music{spec.Id}.acb",awb=$"music{spec.Id}.awb";
        CheckEntries816(music,false,"Music.xml",chart,jacket);
        CheckEntries816(cue,false,"CueFile.xml",acb,awb);
        var hashes=new Dictionary<string,string>(StringComparer.Ordinal);
        void CheckFile(string folder,string file){
            string path=Path.Combine(folder,file);
            using var stream=File.OpenRead(path);
            if(file is "Music.xml" or "CueFile.xml")CheckMetadata816(stream,file,spec);
            else if(file==chart){
                int actual=CheckChart816(stream,spec.Difficulty);
                if(actual!=expectedTotal)throw new InvalidDataException($"C2S 判定总数为 {actual}，预期 {expectedTotal}。");
            }else CheckAsset816(stream,file);
            stream.Position=0;
            hashes.Add(Path.GetRelativePath(package,path).Replace('/','\\'),Convert.ToHexString(SHA256.HashData(stream)));
        }
        CheckFile(music,"Music.xml");
        CheckFile(music,chart);
        CheckFile(music,jacket);
        CheckFile(cue,"CueFile.xml");
        CheckFile(cue,acb);
        CheckFile(cue,awb);
        return hashes;
    }
}
