using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Platform;
using Avalonia.Media.Imaging;

namespace AStudio;

internal static partial class HddExport816
{
    // The editor clock reads song(t - Offset). Stage exactly that PCM stream
    // with the same decoder, then leave both CLI delay mechanisms disabled.
    internal static double AlignWave(string source,int offsetMs,string output,CancellationToken token){
        var clip=DeskAudio.DecodeLocal(source,token);
        long delta=(long)Math.Round(clip.Hz*(offsetMs/1000d),MidpointRounding.AwayFromZero);
        long frameCount=clip.Frames+delta;
        if(frameCount<=0)throw new InvalidDataException("负 Offset 已超出歌曲长度，请调整偏移。");
        long bytes=frameCount*clip.Align;
        if(bytes>int.MaxValue-36||bytes>512L*1024*1024)
            throw new InvalidDataException("加入 Offset 后的音频过长，请检查偏移。");
        using var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536);
        using var w=new BinaryWriter(file);
        w.Write("RIFF"u8);w.Write((int)bytes+36);w.Write("WAVEfmt "u8);
        w.Write(16);w.Write((short)1);w.Write((short)clip.Channels);
        w.Write(clip.Hz);w.Write(clip.Hz*clip.Align);w.Write((short)clip.Align);w.Write((short)16);
        w.Write("data"u8);w.Write((int)bytes);
        if(delta>0){
            var pad=new byte[65536];
            for(long remain=delta*clip.Align;remain>0;remain-=pad.Length){
                token.ThrowIfCancellationRequested();
                w.Write(pad,0,(int)Math.Min(remain,pad.Length));
            }
        }
        foreach(var part in clip.Segments((int)Math.Max(0,-delta))){
            token.ThrowIfCancellationRequested();
            w.Write(part.Block,part.Offset,part.Count);
        }
        w.Flush();
        if(file.Length!=bytes+44)throw new IOException("对齐的音频写入不完整。");
        return frameCount/(double)clip.Hz;
    }

    static string? ImageExt(ReadOnlySpan<byte> data){
        if(data.StartsWith(new byte[]{137,80,78,71,13,10,26,10}))return ".png";
        if(data.StartsWith(new byte[]{255,216,255}))return ".jpg";
        return null;
    }
    const int MaxPicture=20*1024*1024;
    static int TagSize(ReadOnlySpan<byte> field){
        int size=0;
        foreach(byte b in field){if(b>=128)return -1;size=size*128+b;}
        return size;
    }
    static byte[]? Embedded(string file){
        using var f=File.OpenRead(file);
        Span<byte> head=stackalloc byte[10];
        if(f.Length<10)return null;
        f.ReadExactly(head);
        if(!head.StartsWith("ID3"u8)||head[3] is not (3 or 4)||(head[5]&0x80)!=0)return null;
        int size=TagSize(head[6..]);
        if(size<=0||size>MaxPicture+1048576||size>f.Length-10)return null;
        byte[] data=new byte[size];f.ReadExactly(data);
        bool v4=head[3]==4;
        int offset=0;
        if((head[5]&0x40)!=0){
            if(size<4)return null;
            offset=v4?TagSize(data.AsSpan(0,4)):4+BinaryPrimitives.ReadInt32BigEndian(data);
            if(offset<4||offset>size)return null;
        }
        byte[]? first=null;
        while(offset<=size-10){
            var h=data.AsSpan(offset,10);
            int n=v4?TagSize(h[4..8]):BinaryPrimitives.ReadInt32BigEndian(h[4..8]);
            offset+=10;
            if(n<=0||n>size-offset)break;
            var frame=data.AsSpan(offset,n);offset+=n;
            if(!h.StartsWith("APIC"u8)||n<10||n>MaxPicture||h[9]!=0)continue;
            // Sniff the picture after MIME, type and description. Some podcasts
            // label a PNG image/jpeg. Prefer cover (front), then any valid APIC.
            int mimeEnd=frame[1..].IndexOf((byte)0)+1;
            if(mimeEnd<2||mimeEnd>n-3)continue;
            int i=mimeEnd+2,unit=frame[0] is 1 or 2?2:1;
            while(i<=n-unit&&(frame[i]!=0||unit==2&&frame[i+1]!=0))i+=unit;
            i+=unit;
            if(i>=n||ImageExt(frame[i..])==null)continue;
            if(frame[mimeEnd+1]==3)return frame[i..].ToArray();
            first??=frame[i..].ToArray();
        }
        return first;
    }

    // A built-in jacket for a new project without an image. The mark is
    // rasterised locally, without a font, downloaded art or game resources.
    static byte[] StudioCover(){
        const int side=600;
        var pixels=new byte[side*side*4];
        for(int y=0,o=0;y<side;y++)for(int x=0;x<side;x++){
            double u=x/(double)side,v=y/(double)side;
            double axis=Math.Abs(u-.5);
            bool stroke=v>=.21&&v<.745&&Math.Abs(axis-(v-.21)*.455)<.061;
            bool bar=v is >=.528 and <.611&&axis<.16;
            bool beat=v is >=.805 and <.824&&axis<.25&&x%15<9;
            bool accent=stroke||bar||beat;
            double stripe=(x+y)%96<3?8:0;
            pixels[o++]=(byte)(accent?216:35+36*(1-v)+stripe);
            pixels[o++]=(byte)(accent?235:21+25*(1-v)+stripe);
            pixels[o++]=(byte)(accent?84+65*u:10+12*(1-v)+stripe);
            pixels[o++]=255;
        }
        var pinned=GCHandle.Alloc(pixels,GCHandleType.Pinned);
        try{
            using var bm=new Bitmap(PixelFormat.Bgra8888,AlphaFormat.Opaque,pinned.AddrOfPinnedObject(),
                new PixelSize(side,side),new Vector(96,96),side*4);
            using var output=new MemoryStream();
            bm.Save(output);return output.ToArray();
        }finally{pinned.Free();}
    }

    static (string Path,string Source) StageCover(string work,string? selected,string song){
        byte[] bytes;string source;
        if(!string.IsNullOrEmpty(selected)){
            if(!Path.IsPathFullyQualified(selected)||selected.StartsWith(@"\\",StringComparison.Ordinal))
                throw new InvalidDataException("请选择本机上的 PNG 或 JPG 封面。");
            using var f=File.OpenRead(selected);
            if(f.Length is <8 or >MaxPicture)throw new InvalidDataException("封面不可为空或大于 20 MiB。");
            bytes=new byte[(int)f.Length];f.ReadExactly(bytes);
            source="自选图片";
        }else if(Embedded(song) is {} picture){
            bytes=picture;source="音乐内嵌图片";
        }else{
            bytes=StudioCover();source="A Studio 默认图";
        }
        var ext=ImageExt(bytes)??throw new InvalidDataException("无法识别封面，请选择 PNG 或 JPG 文件。");
        string image=Path.Combine(work,"cover"+ext);
        WriteNew(image,bytes);return (image,source);
    }
}
