using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AStudio;

internal static partial class ProjectPack813
{
    internal sealed record Info(string Title,int OffsetMs,string? Song,string? AudioHash,string PackageHash);
    internal sealed record Contents(Info Meta,string ChartName,byte[] Chart,byte[] Journal,byte[]? Origin,byte[]? Layer,byte[]? Music);

    sealed record Part(string Name,int Bytes,string SHA256);
    sealed record Manifest(int Schema,string Title,int OffsetMs,string? Song,Part Chart,Part Journal,
        Part? Origin,Part? Layer,Part? Music);
    sealed record Envelope(Manifest Project,string SHA256);
    const string Index="manifest.json";
    const int IndexLimit=16*1024,LayerLimit=PathBook.Capacity-2048,AudioLimit=256*1024*1024;
    const int MaxBytes=3*LedgerSize.Limit+LayerLimit+AudioLimit+IndexLimit+4096;
    static readonly UTF8Encoding Utf8=new(false,true);
    static readonly JsonSerializerOptions Strict=new(LabFiles.Json){
        AllowDuplicateProperties=false,MaxDepth=5,RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true
    };

    static void Check([DoesNotReturnIf(false)] bool valid,string message){
        if(!valid)throw new InvalidDataException(message);
    }
    static string Hash(Stream input){
        input.Position=0;
        return Convert.ToHexStringLower(SHA256.HashData(input));
    }
    internal static bool SamePackage91(FileStream stream,Info expected)=>
        stream.Length is >0 and <=MaxBytes&&Hash(stream)==expected.PackageHash;
    static byte[] Encode(Manifest project){
        string hash=LabFiles.Digest(JsonSerializer.SerializeToUtf8Bytes(project,Strict));
        return JsonSerializer.SerializeToUtf8Bytes(new Envelope(project,hash),Strict);
    }
    static string Revision(string name){
        const string error="工程包中的谱面文件名不符合 F8 导出规则。";
        Check(name is {Length:>0 and <=100}&&name.StartsWith("desk-",StringComparison.Ordinal)&&
            name.EndsWith(".mgxc",StringComparison.Ordinal),error);
        var stem=name[..^5];
        int first=stem.LastIndexOf("-r",StringComparison.Ordinal),last=stem.LastIndexOf('-');
        Check(first>=6&&last>=first+8&&stem.Length==last+33,error);
        var id=stem[5..first];
        var revision=stem[(first+2)..last];
        Check((id is "B" or "T" or "G"||DeskSeeds.IsSample(id))&&
            int.TryParse(revision,NumberStyles.None,CultureInfo.InvariantCulture,out int value)&&
            value.ToString("D6",CultureInfo.InvariantCulture)==revision&&
            Guid.TryParseExact(stem.AsSpan(last+1),"N",out var suffix)&&suffix!=Guid.Empty&&
            suffix.ToString("N")==stem[(last+1)..],error);
        return revision;
    }
    static string? Metadata(string title,int offset,string? song){
        Check(DeskStore.GoodName(title)&&offset is >=-3600000 and <=3600000,"工程名称或音频偏移不合法。");
        return song==null?null:"music"+ProjectSound813.Extension(song);
    }
    static string FileTitle(string title){
        var invalid=Path.GetInvalidFileNameChars();
        var stem=new string(title.Select(c=>c=='.'||invalid.Contains(c)?'_':c).ToArray()).Trim(' ','_');
        return stem.Length==0?"A Studio":stem;
    }
    static void Write(ZipArchive zip,string name,Stream input){
        var entry=zip.CreateEntry(name,CompressionLevel.NoCompression);
        entry.ExternalAttributes=0;
        entry.LastWriteTime=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
        using var target=entry.Open();
        input.Position=0;
        input.CopyTo(target);
    }
    internal static string Save(string chartPath,string title,int offsetMs,string? song,string? audioPath,string? audioHash){
        string? music=Metadata(title,offsetMs,song);
        Check((music==null)==(audioPath==null)&&(music==null)==(audioHash==null),"工程包的音频名称、缓存或摘要不完整。");
        LabFiles.GuardFile(chartPath);
        var chartName=Path.GetFileName(chartPath);
        var revision=Revision(chartName);
        var pins=new List<SafeFileHandle>();
        var inputs=new List<(Part Part,FileStream Source)>();
        try{
            string folder=DeskExports.PinDirectory(Path.GetDirectoryName(chartPath)!,pins);
            if(audioPath!=null){
                LabFiles.GuardFile(audioPath);
                Check(audioPath.StartsWith(DeskProgram.Data+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),
                    "只能附带工作台已缓存的音频。");
                DeskExports.PinDirectory(Path.GetDirectoryName(audioPath)!,pins);
            }
            Part Add(string path,string name,int limit,bool audio=false){
                LabFiles.GuardFile(path);
                Check((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Offline|
                    FileAttributes.Directory|FileAttributes.Device))==0,
                    "工程包来源必须为普通本地文件。");
                var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
                try{
                    LabFiles.CheckHandle(source);
                    Check(source.Length>0&&source.Length<=limit,"工程包文件为空或超过容量上限。");
                    if(audio)ProjectSound813.CheckAudio(source,Path.GetExtension(name));
                    var part=new Part(name,(int)source.Length,Hash(source));
                    if(audio)Check(part.SHA256==audioHash,"缓存音频已变化，请重新选择音乐。");
                    inputs.Add((part,source));
                    return part;
                }catch{source.Dispose();throw;}
            }
            Part? Optional(string extension,int limit){
                var path=Path.ChangeExtension(chartPath,extension);
                var actual=Directory.EnumerateFileSystemEntries(folder,Path.GetFileName(path)).SingleOrDefault();
                if(actual==null)return null;
                Check(path==actual,"配套文件与 F8 谱面的名称不一致。");
                return Add(path,Path.GetFileName(path),limit);
            }
            var project=new Manifest(1,title,offsetMs,song,
                Add(chartPath,chartName,LedgerSize.Limit),
                Add(Path.ChangeExtension(chartPath,".journal.json"),Path.ChangeExtension(chartName,".journal.json"),LedgerSize.Limit),
                Optional(".origin",LedgerSize.Limit),Optional(".paths.json",LayerLimit),
                music==null?null:Add(audioPath!,music,AudioLimit,true));
            string token=Guid.NewGuid().ToString("N");
            string output=Path.Combine(folder,$"{FileTitle(title)}-r{revision}-{token[..12]}.astudio");
            string pending=Path.Combine(folder,"pack-"+token+".part");
            LabFiles.GuardFile(output);LabFiles.GuardFile(pending);
            using var file=new FileStream(pending,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read|FileShare.Delete);
            LabFiles.CheckHandle(file);
            _=WriteVerified(file,project,inputs.Select(item=>(item.Part,(Stream)item.Source)));
            LabFiles.CheckHandle(file);
            File.Move(pending,output,false);
            return output;
        }finally{
            foreach(var item in inputs)item.Source.Dispose();
            foreach(var pin in pins)pin.Dispose();
        }
    }

    static Contents WriteVerified(FileStream file,Manifest project,IEnumerable<(Part,Stream)> inputs){
        using var manifest=new MemoryStream(Encode(project),false);
        Check(manifest.Length<=IndexLimit,"工程包清单过长。");
        using(var zip=new ZipArchive(file,ZipArchiveMode.Create,true,Utf8)){
            Write(zip,Index,manifest);
            foreach(var (part,source) in inputs)Write(zip,part.Name,source);
        }
        file.Flush(true);
        return Verify(file,project);
    }

    // This format uses a small, flat, stored ZIP. Bound the directory before
    // allocating payloads and require one contiguous local record per entry.
    readonly record struct Entry(string Name,long Position,int Size,uint Crc);
    static ushort U16(ReadOnlySpan<byte> bytes,int offset)=>BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
    static uint U32(ReadOnlySpan<byte> bytes,int offset)=>BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
    static Entry[] DirectoryOf(FileStream stream){
        const string error="工程包 ZIP 目录、条目名称或大小异常。";
        long length=stream.Length;
        Check(length is >=22 and <=MaxBytes,error);
        Span<byte> end=stackalloc byte[22];
        stream.Position=length-end.Length;stream.ReadExactly(end);
        int count=U16(end,10);
        long size=U32(end,12),start=U32(end,16);
        Check(U32(end,0)==0x06054b50&&U32(end,4)==0&&count is >=3 and <=6&&U16(end,8)==count&&
            U16(end,20)==0&&size<=count*(46+128)&&start+size==length-22,error);
        var directory=new byte[(int)size];
        stream.Position=start;stream.ReadExactly(directory);
        var entries=new Entry[count];
        int pos=0;
        long offset=0;
        Span<byte> local=stackalloc byte[30+128];
        for(int i=0;i<count;i++){
            var record=directory.AsSpan(pos);
            Check(record.Length>=46&&U32(record,0)==0x02014b50,error);
            int n=U16(record,28);
            long bytes=U32(record,24);
            Check(n is >0 and <=128&&record.Length>=46+n&&U16(record,8) is 0 or 0x800&&
                U16(record,10)==0&&U32(record,20)==bytes&&bytes is >0 and <=AudioLimit&&
                U32(record,30)==0&&U32(record,34)==0&&U32(record,38)==0&&
                U32(record,42)==offset&&offset+30+n+bytes<=start,error);
            stream.Position=offset;stream.ReadExactly(local[..(30+n)]);
            var name=record.Slice(46,n);
            Check(U32(local,0)==0x04034b50&&local[4..30].SequenceEqual(record[6..32])&&
                local.Slice(30,n).SequenceEqual(name)&&name.IndexOfAnyExcept(
                    "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.-"u8)<0,error);
            entries[i]=new(Encoding.ASCII.GetString(name),offset+30+n,(int)bytes,U32(record,16));
            offset+=30+n+bytes;
            pos+=46+n;
        }
        Check(pos==size&&offset==start&&entries[0].Name==Index&&
            entries.Select(e=>e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==count,error);
        return entries;
    }
    static readonly uint[] CrcTable=Enumerable.Range(0,256).Select(i=>{
        uint c=(uint)i;
        for(int bit=0;bit<8;bit++)c=(c>>1)^((c&1)==0?0u:0xedb88320u);
        return c;
    }).ToArray();
    static byte[] Payload(FileStream stream,Entry entry,int limit){
        Check(entry.Size<=limit,"工程包条目超过容量上限。");
        byte[] raw=new byte[entry.Size];
        stream.Position=entry.Position;stream.ReadExactly(raw);
        uint crc=uint.MaxValue;
        foreach(byte b in raw)crc=CrcTable[(byte)(crc^b)]^(crc>>8);
        Check(~crc==entry.Crc,"工程包 ZIP 条目校验失败。");
        return raw;
    }
    static Contents Verify(FileStream stream,Manifest? expected){
        var entries=DirectoryOf(stream);
        var index=Payload(stream,entries[0],IndexLimit);
        var project=JsonSerializer.Deserialize<Envelope>(index,Strict)?.Project
            ??throw new InvalidDataException("工程包缺少清单。");
        Check(project.Schema==1&&project.Chart!=null&&project.Journal!=null&&
            index.AsSpan().SequenceEqual(Encode(project))&&(expected==null||project==expected),"工程包清单或摘要不符。");
        string chart=project.Chart.Name;
        _=Revision(chart);
        string? music=Metadata(project.Title,project.OffsetMs,project.Song);
        Check((music==null)==(project.Music==null),"工程包音频记录不完整。");
        int next=1;
        // Validate every slot, including the optional tail, before reading
        // the first potentially large chart or audio payload.
        void Slot(Part part,string name,int limit){
            Check(next<entries.Length&&entries[next].Name==name&&part.Name==name&&part.Bytes==entries[next].Size&&
                part.Bytes<=limit&&part.SHA256 is {Length:64}&&part.SHA256.AsSpan().IndexOfAnyExcept("0123456789abcdef")<0,
                "工程包缺少文件、条目超限或与清单不符。");
            next++;
        }
        Slot(project.Chart,chart,LedgerSize.Limit);
        Slot(project.Journal,Path.ChangeExtension(chart,".journal.json"),LedgerSize.Limit);
        if(project.Origin!=null)Slot(project.Origin,Path.ChangeExtension(chart,".origin"),LedgerSize.Limit);
        if(project.Layer!=null)Slot(project.Layer,Path.ChangeExtension(chart,".paths.json"),LayerLimit);
        if(project.Music!=null)Slot(project.Music,music!,AudioLimit);
        Check(next==entries.Length,"工程包中存在多余的文件。");
        next=1;
        byte[] Take(Part part){
            var raw=Payload(stream,entries[next++],part.Bytes);
            Check(LabFiles.Digest(raw)==part.SHA256,"工程包文件摘要不符。");
            return raw;
        }
        var body=Take(project.Chart);
        var journal=Take(project.Journal);
        var origin=project.Origin==null?null:Take(project.Origin);
        var layer=project.Layer==null?null:Take(project.Layer);
        var audio=project.Music==null?null:Take(project.Music);
        if(audio!=null){
            using var input=new MemoryStream(audio,false);
            ProjectSound813.CheckAudio(input,Path.GetExtension(music!));
        }
        return new(new(project.Title,project.OffsetMs,project.Song,project.Music?.SHA256,Hash(stream)),
            chart,body,journal,origin,layer,audio);
    }
    internal static Contents Read(FileStream stream){
        ArgumentNullException.ThrowIfNull(stream);
        Check(stream.CanRead&&stream.CanSeek,"无法读取工程包。");
        long position=stream.Position;
        try{return Verify(stream,null);}
        catch(Exception e)when(e is JsonException or EndOfStreamException or EncoderFallbackException){
            throw new InvalidDataException("工程包清单无效或数据不完整。",e);
        }finally{stream.Position=position;}
    }
}
