using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace AStudio;

// The caller owns transport time. There is no implicit Play after loading or seeking.
internal sealed partial class DeskAudio : IDisposable
{
    const int BlockSize = 4 * 1024 * 1024;
    internal const int MaxBytes = 192 * 1024 * 1024;
    const double DriftSeconds = .080;
    readonly object gate = new();
    readonly SemaphoreSlim serial = new(1, 1);
    readonly Func<string, CancellationToken, Clip> decode;
    readonly Func<IOutput> create;
    CancellationTokenSource? pending;
    Clip? clip;
    IOutput? output;
    string? error;
    bool disposed, blocked;
    double offset, speed;
    double bgmVolume81 = 1, hitVolume81 = 1;
    long driftStart,offSince813;
    int corrections,direction813;

    internal bool Loaded { get { lock (gate) return clip != null; } }
    internal double DurationSeconds { get { lock (gate) return clip?.Seconds ?? 0; } }
    internal string? Error { get { lock (gate) return error; } }
    internal bool Silent { get; }
    internal (double Bgm, double Hit) Volumes81 { get { lock (gate) return (bgmVolume81, hitVolume81); } }

    internal void SetVolumes81(double bgm, double hit)
    {
        if (bgm is not (>= 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(bgm));
        if (hit is not (>= 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(hit));
        lock (gate)
        {
            if (disposed) return;
            if (hitVolume81 != hit)
            {
                hitVolume81 = hit;
                answers?.SetGain((float)hit);
            }
            if (bgmVolume81 == bgm) return;
            bgmVolume81 = bgm;
            try { output?.MasterGain((float)bgm); }
            catch (Exception) { OutputFault(); }
        }
    }
    static bool ForceSilent => Environment.GetEnvironmentVariable("ASTUDIO_AUDIO_SILENT") == "1";

    internal DeskAudio(bool silent = false)
    {
        Silent = silent || ForceSilent;
        decode = Media.Decode;
        create = () => Silent || ForceSilent ? new SilentOutput() : new NativeOutput();
    }

    // Test seam. No real device, file, URI or system clock is required by this constructor.
    internal DeskAudio(Func<string, CancellationToken, Clip> decoder, Func<IOutput> factory)
    {
        Silent = true;
        decode = decoder;
        create = factory;
    }

    static string DecodeError(Exception ex) => ex is InvalidDataException ? ex.Message :
        ex is DllNotFoundException or EntryPointNotFoundException ?
        "缺少 Windows 媒体组件，无法解码本地音频。" :
        "无法读取或解码音频，请检查文件、权限和格式。";

    // Prepare without interrupting the active document's audio. Only adopt
    // the clip after the new chart has been committed and activated.
    internal static Clip DecodeLocal(string path, CancellationToken token)
    {
        try
        {
            var ready = Media.Decode(path, token);
            ready.Validate();
            token.ThrowIfCancellationRequested();
            return ready;
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            throw new InvalidDataException(DecodeError(ex), ex);
        }
    }

    internal void UsePrepared(Clip ready)
    {
        ready.Validate();
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Unload();
            clip = ready;
        }
    }

    internal async Task LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CancellationTokenSource request;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            pending?.Cancel();
            pending = request = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Stop();
            error = null;
            blocked = false;
        }
        var token = request.Token;
        try
        {
            await serial.WaitAsync(token).ConfigureAwait(false);
            try
            {
                Clip ready;
                try
                {
                    ready = await Task.Run(() => decode(path, token), token).ConfigureAwait(false);
                    ready.Validate();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    lock (gate)
                    {
                        token.ThrowIfCancellationRequested();
                        error = DecodeError(ex);
                        throw new InvalidDataException(error, ex);
                    }
                }
                lock (gate)
                {
                    token.ThrowIfCancellationRequested();
                    clip = ready;
                    error = null;
                }
            }
            finally { serial.Release(); }
        }
        finally
        {
            lock (gate)
            {
                if (ReferenceEquals(pending, request)) pending = null;
                request.Dispose();
            }
        }
    }

    // Positive offset delays the first sample. Call with seek=true for a discontinuity,
    // including small steps that fall inside the normal clock-drift tolerance.
    // A nonzero stamp is the instant a new source actually started. The
    // transport can then exclude time spent opening or recreating the device.
    internal long Sync(double chartSeconds, double rate, double offsetSeconds, bool playing, bool seek = false)
    {
        lock (gate)
        {
            if (disposed || pending != null || clip == null) return 0;
            // A failed replacement keeps the previous clip. A new playback
            // pass may begin in offset silence before creating an output.
            if (playing && seek) error = null;
            var seconds = chartSeconds - offsetSeconds;
            if (!playing || !double.IsFinite(seconds) || !double.IsFinite(rate) ||
                rate < .25 || rate > 2 || seconds < 0 || seconds >= clip.Seconds)
            {
                Stop();
                blocked = false;
                return 0;
            }
            if (blocked && !seek) return 0;
            int target = Math.Min(clip.Frames - 1, (int)Math.Floor(seconds * clip.Hz));
            long sourceStart=0;
            try
            {
                if (output == null || seek || offsetSeconds != offset)
                {
                    if (output == null)
                    {
                        output = create();
                        output.MasterGain((float)bgmVolume81);
                    }
                    output.Start(clip, target, rate);
                    sourceStart=Stopwatch.GetTimestamp();
                    direction813=0;
                    corrections = 0;
                }
                else if (PersistentDrift813(output.Position-target,clip.Hz,Stopwatch.GetTimestamp()))
                {
                    var now = Stopwatch.GetTimestamp();
                    if (corrections == 0 || Stopwatch.GetElapsedTime(driftStart, now).TotalSeconds >= 2)
                    {
                        corrections = 0;
                        driftStart = now;
                    }
                    if (++corrections > 4) throw new IOException("音频输出时钟未前进。");
                    output.Start(clip, target, rate);
                    sourceStart=Stopwatch.GetTimestamp();
                    direction813=0;
                }
                else if (speed != rate) output.Rate(rate);
                speed = rate;
                offset = offsetSeconds;
                error = null;
                blocked = false;
            }
            catch (Exception) { OutputFault(); return 0; }
            return sourceStart;
        }
    }

    // One late position query during a task switch does not justify tearing
    // down a live source. Explicit seeks and offset edits bypass this filter.
    bool PersistentDrift813(long errorFrames,int hz,long now)
    {
        int direction=Math.Abs(errorFrames)<=hz*DriftSeconds?0:Math.Sign(errorFrames);
        if(direction!=direction813){direction813=direction;offSince813=now;return false;}
        return direction!=0&&Stopwatch.GetElapsedTime(offSince813,now).TotalMilliseconds>=45;
    }

    void OutputFault()
    {
        Stop();
        blocked = true; // Do not reopen a failing device every timer tick.
        error = "音频输出中断，已静音。请检查输出设备，暂停后重新播放。";
    }

    void Stop()
    {
        direction813=0;
        var old = output;
        output = null;
        if (old != null)
        {
            try { old.Dispose(); }
            catch (Exception) { error = "音频输出释放失败。"; }
        }
    }

    internal void Pause()
    {
        lock (gate) { Stop(); CutHits(); blocked = false; }
    }

    internal void Unload()
    {
        lock (gate)
        {
            pending?.Cancel();
            Stop();
            CutHits();
            clip = null;
            error = null;
            blocked = false;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            CloseHits();
            Unload();
        }
        // In-flight loads own their semaphore releases and CancellationTokenSources.
    }

    // PCM16 blocks are frame-aligned for mono and stereo. Resuming mid-wave
    // adds at most one short prefix buffer to the existing 48 buffers.
    internal sealed class Clip(int hz, int channels)
    {
        internal readonly int Hz = hz, Channels = channels;
        internal readonly List<byte[]> Blocks = new();
        internal int Length { get; private set; }
        internal int Align => Channels * 2;
        internal int Frames => Length / Align;
        internal double Seconds => Frames / (double)Hz;
        internal static Clip SingleBlock(int hz,byte[] pcm)
        {
            if(pcm.Length>BlockSize)throw new InvalidDataException();
            var result=new Clip(hz,1){Length=pcm.Length};
            result.Blocks.Add(pcm);
            result.Validate();
            return result;
        }
        internal void Validate()
        {
            if (Channels is not (1 or 2) || Hz is < 8000 or > 192000 || Length == 0 || Length % Align != 0)
                throw new InvalidDataException("需要有效的单声道或立体声 WAV / MP3 文件。");
        }
        internal void Copy(nint pointer, int count)
        {
            if (count < 0 || count > MaxBytes - Length)
                throw new InvalidDataException("解码后的音频超过 192 MiB，请使用较短的文件。");
            while (count > 0)
            {
                int offset = Length % BlockSize;
                if (offset == 0) Blocks.Add(GC.AllocateUninitializedArray<byte>(BlockSize));
                int n = Math.Min(count, BlockSize - offset);
                Marshal.Copy(pointer, Blocks[^1], offset, n);
                pointer += n;
                Length += n;
                count -= n;
            }
        }
        internal IEnumerable<(byte[] Block, int Offset, int Count, bool End)> Segments(int firstFrame)
        {
            if (firstFrame < 0 || firstFrame >= Frames) throw new ArgumentOutOfRangeException(nameof(firstFrame));
            int pos = firstFrame * Align;
            while (pos < Length)
            {
                int offset = pos % BlockSize;
                int n = Math.Min(Length - pos, BlockSize - offset);
                yield return (Blocks[pos / BlockSize], offset, n, pos + n == Length);
                pos += n;
            }
        }
        internal IEnumerable<(byte[] Block,int Offset,int Count,bool End)> Playback813(int firstFrame,double rate)
        {
            if(firstFrame<0||firstFrame>=Frames)throw new ArgumentOutOfRangeException(nameof(firstFrame));
            if(firstFrame>0){
                // The copy spans block boundaries when necessary. Preserve the
                // source PCM, every sample position and the overall frame count.
                int ramp=Math.Max(2,(int)Math.Round(Hz*rate*.004));
                int frames=Math.Min(Frames-firstFrame,ramp);
                var prefix=new byte[frames*Align];
                int bytes=0;
                foreach(var part in Segments(firstFrame)){
                    int size=Math.Min(prefix.Length-bytes,part.Count);
                    Buffer.BlockCopy(part.Block,part.Offset,prefix,bytes,size);
                    bytes+=size;
                    if(bytes==prefix.Length)break;
                }
                FadeIn813(prefix,Channels,ramp);
                firstFrame+=frames;
                yield return (prefix,0,prefix.Length,firstFrame==Frames);
                if(firstFrame==Frames)yield break;
            }
            foreach(var part in Segments(firstFrame))yield return part;
        }
        static void FadeIn813(byte[] head,int channels,int ramp)
        {
            var samples=MemoryMarshal.Cast<byte,short>(head.AsSpan());
            for(int i=0;i<samples.Length;i+=channels){
                double t=(i/channels)/(double)(ramp-1),gain=t*t*(3-2*t);
                for(int c=0;c<channels;c++)samples[i+c]=(short)Math.Round(samples[i+c]*gain);
            }
        }
    }

    internal interface IOutput : IDisposable
    {
        void MasterGain(float gain);
        void Start(Clip audio, int firstFrame, double rate);
        void Rate(double rate);
        long Position { get; }
    }

    sealed class SilentOutput : IOutput
    {
        readonly Stopwatch clock = new();
        long frame;
        int hz, end;
        double speed;
        public void MasterGain(float gain) { }
        public long Position => Math.Min(end, frame + (long)(clock.Elapsed.TotalSeconds * hz * speed));
        public void Start(Clip audio, int firstFrame, double rate)
        {
            hz = audio.Hz; end = audio.Frames; frame = firstFrame; speed = rate;
            clock.Restart();
        }
        public void Rate(double rate) { frame = Position; speed = rate; clock.Restart(); }
        public void Dispose() => clock.Stop();
    }

    static void Check(int code)
    {
        if (code < 0) Marshal.ThrowExceptionForHR(code, -1);
    }

    // SDK vtable slots include IUnknown for MF and IXAudio2. IXAudio2Voice has no IUnknown.
    static T Method<T>(nint instance, int slot) where T : Delegate
    {
        if (instance == 0) throw new InvalidOperationException();
        return Marshal.GetDelegateForFunctionPointer<T>(
            Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Wave
    {
        internal ushort Tag, Channels;
        internal uint Hz, Average;
        internal ushort Align, Bits, Extra;
    }

    static class Media
    {
        [DllImport("ole32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int CoInitializeEx(nint reserved, uint flags);
        [DllImport("ole32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern void CoUninitialize();
        [DllImport("mfplat.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int MFStartup(uint version, uint flags);
        [DllImport("mfplat.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int MFShutdown();
        [DllImport("mfplat.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int MFCreateFile(uint access, uint open, uint flags, string path, out nint stream);
        [DllImport("mfreadwrite.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int MFCreateSourceReaderFromByteStream(nint stream, nint attributes, out nint reader);
        [DllImport("mfplat.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int MFCreateMediaType(out nint type);
        [DllImport("mfplat.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int MFCreateWaveFormatExFromMFMediaType(nint type, out nint wave, out uint bytes, uint flags);

        const uint Audio = 0xFFFFFFFD, All = 0xFFFFFFFE;
        delegate int Select(nint reader, uint stream, int enable);
        delegate int SetGuid(nint type, in Guid key, in Guid value);
        delegate int SetUInt(nint type, in Guid key, uint value);
        delegate int SetType(nint reader, uint stream, nint reserved, nint type);
        delegate int GetTypeOfStream(nint reader, uint stream, out nint type);
        delegate int Read(nint reader, uint stream, uint flags, out uint index,
            out uint status, out long timestamp, out nint sample);
        delegate int Contiguous(nint sample, out nint buffer);
        delegate int LockBytes(nint buffer, out nint data, out uint capacity, out uint count);
        delegate int UnlockBytes(nint buffer);

        // No URL resolver, mapped network drive, device namespace, alternate stream or redirect.
        static string LocalPath(string path)
        {
            const string problem = "请选择本地磁盘上的 WAV 或 MP3 普通文件。";
            if (string.IsNullOrWhiteSpace(path) || path.Length < 4 || !char.IsAsciiLetter(path[0]) ||
                path[1] != ':' || path[2] is not ('\\' or '/') || path.AsSpan(2).Contains(':'))
                throw new InvalidDataException(problem);
            var full = Path.GetFullPath(path);
            var ext = Path.GetExtension(full);
            if (!ext.Equals(".wav", StringComparison.OrdinalIgnoreCase) &&
                !ext.Equals(".mp3", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(problem);
            string root = full[..3];
            if (new DriveInfo(root).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram))
                throw new InvalidDataException(problem);
            string part = root;
            foreach (var name in full[3..].Split('\\'))
            {
                part = Path.Combine(part, name);
                if ((File.GetAttributes(part) & (FileAttributes.Offline | FileAttributes.ReparsePoint)) != 0)
                    throw new InvalidDataException(problem);
            }
            return full;
        }

        internal static Clip Decode(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string full = LocalPath(path);
            using var file = File.OpenRead(full);
            if (file.Length < 12 || file.Length > 256L * 1024 * 1024)
                throw new InvalidDataException("音频文件过短或超过 256 MiB。");
            Span<byte> header = stackalloc byte[12];
            file.ReadExactly(header);
            bool wave = full.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
            if (wave ? !header.StartsWith("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8) ||
                    System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) + 8L > file.Length
                : !header.StartsWith("ID3"u8) && !(header[0] == 255 && (header[1] & 0xE6) == 0xE2))
                throw new InvalidDataException("文件头损坏，或文件内容与 WAV / MP3 扩展名不符。");
            token.ThrowIfCancellationRequested();
            Check(CoInitializeEx(0, 0)); // COINIT_MULTITHREADED on the decoder worker.
            try
            {
                Check(MFStartup(0x20070, 1)); // MFSTARTUP_NOSOCKET
                try { return ReadFile(full, token); }
                finally { MFShutdown(); }
            }
            finally { CoUninitialize(); }
        }

        static Clip ReadFile(string path, CancellationToken token)
        {
            nint stream = 0, reader = 0;
            try
            {
                Check(MFCreateFile(1, 0, 0, path, out stream)); // Read only, existing file.
                Check(MFCreateSourceReaderFromByteStream(stream, 0, out reader));
                token.ThrowIfCancellationRequested();
                var select = Method<Select>(reader, 4);
                Check(select(reader, All, 0));
                Check(select(reader, Audio, 1));
                var audio = Configure(reader);
                var read = Method<Read>(reader, 9);
                int empty = 0;
                for (;;)
                {
                    token.ThrowIfCancellationRequested();
                    nint sample = 0;
                    try
                    {
                        Check(read(reader, Audio, 0, out _, out uint status, out _, out sample));
                        token.ThrowIfCancellationRequested();
                        if ((status & 1) != 0) throw new InvalidDataException("音频流损坏。");
                        if ((status & 0x20) != 0)
                        {
                            // A decoder may refine the requested partial media type on first output.
                            var current = CurrentFormat(reader);
                            if (audio.Length == 0) audio = current;
                            else if (audio.Hz != current.Hz || audio.Channels != current.Channels)
                                throw new InvalidDataException("音频流中途更改采样率或声道数。");
                        }
                        int before = audio.Length;
                        if (sample != 0) Append(sample, audio);
                        if ((status & 2) != 0) break; // MF_SOURCE_READERF_ENDOFSTREAM
                        if (audio.Length > before) empty = 0;
                        else if (++empty > 128) throw new InvalidDataException("音频流没有有效数据。");
                    }
                    finally { if (sample != 0) Marshal.Release(sample); }
                }
                audio.Validate();
                return audio;
            }
            finally
            {
                if (reader != 0) Marshal.Release(reader);
                if (stream != 0) Marshal.Release(stream);
            }
        }

        static Clip Configure(nint reader)
        {
            nint request = 0;
            try
            {
                Check(MFCreateMediaType(out request));
                var set = Method<SetGuid>(request, 24);
                Check(set(request, new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"),
                    new Guid("73647561-0000-0010-8000-00aa00389b71"))); // MFMediaType_Audio
                Check(set(request, new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
                    new Guid("00000001-0000-0010-8000-00aa00389b71"))); // MFAudioFormat_PCM
                Check(Method<SetUInt>(request, 21)(request, new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), 16));
                Check(Method<SetType>(reader, 7)(reader, Audio, 0, request));
                return CurrentFormat(reader);
            }
            finally { if (request != 0) Marshal.Release(request); }
        }

        static Clip CurrentFormat(nint reader)
        {
            nint current = 0, format = 0;
            try
            {
                Check(Method<GetTypeOfStream>(reader, 6)(reader, Audio, out current));
                Check(MFCreateWaveFormatExFromMFMediaType(current, out format, out uint bytes, 0));
                if (bytes < 18 || format == 0) throw new InvalidDataException("音频格式信息不完整。");
                var f = Marshal.PtrToStructure<Wave>(format);
                if (f.Tag != 1 || f.Bits != 16 || f.Channels is not (1 or 2) ||
                    f.Align != f.Channels * 2 || f.Hz is < 8000 or > 192000)
                    throw new InvalidDataException("需要可解码为 16 位单声道或立体声的 WAV / MP3 文件。");
                return new Clip((int)f.Hz, f.Channels);
            }
            finally
            {
                if (format != 0) Marshal.FreeCoTaskMem(format);
                if (current != 0) Marshal.Release(current);
            }
        }

        static void Append(nint sample, Clip audio)
        {
            nint buffer = 0;
            try
            {
                Check(Method<Contiguous>(sample, 41)(sample, out buffer));
                Check(Method<LockBytes>(buffer, 3)(buffer, out var data, out uint capacity, out uint size));
                try
                {
                    if (size > capacity || (size != 0 && data == 0))
                        throw new InvalidDataException("音频解码缓冲区异常。");
                    audio.Copy(data, checked((int)size));
                }
                finally { Check(Method<UnlockBytes>(buffer, 4)(buffer)); }
            }
            finally { if (buffer != 0) Marshal.Release(buffer); }
        }
    }

    // XAudio2 2.9 (Windows 10/11). Load and Pause never create an engine.
    sealed partial class NativeOutput : IOutput
    {
        [DllImport("xaudio2_9.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int XAudio2Create(out nint engine, uint flags, uint processor);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct AudioBuffer
        {
            internal uint Flags, Bytes;
            internal nint Data;
            internal uint Begin, Length, LoopBegin, LoopLength, LoopCount;
            internal nint Context;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct State
        {
            internal nint Context;
            internal uint Queued;
            internal ulong Played;
        }

        delegate int Master(nint engine, out nint master, uint channels, uint hz, uint flags,
            nint device, nint effects, int category);
        delegate int Source(nint engine, out nint voice, in Wave format, uint flags, float maxRate,
            nint callback, nint sends, nint effects);
        delegate void Destroy(nint voice);
        delegate int Play(nint voice, uint flags, uint operation);
        delegate int Submit(nint voice, in AudioBuffer data, nint wma);
        delegate void GetState(nint voice, out State state, uint flags);
        delegate int Frequency(nint voice, float ratio, uint operation);

        nint engine, master, voice;
        float masterGain = 1;

        // Set before the first Play so a muted channel never emits a full-level transient.
        public void MasterGain(float gain)
        {
            masterGain = gain;
            if (master != 0) Check(Method<SetVolume>(master, 12)(master, gain, 0));
        }
        int first, last, count;
        readonly GCHandle[] pins = new GCHandle[MaxBytes / BlockSize+1];
        GetState? query;

        void Setup(Clip audio, int firstFrame, double rate)
        {
            if (ForceSilent || !OperatingSystem.IsWindows() || IntPtr.Size != 8 ||
                Marshal.SizeOf<Wave>() != 18 || Marshal.SizeOf<AudioBuffer>() != 44 ||
                Marshal.SizeOf<State>() != 20) throw new PlatformNotSupportedException();
            if (engine == 0)
            {
                Check(XAudio2Create(out engine, 0, 1));
                Check(Method<Master>(engine, 7)(engine, out master, 0, 0, 0, 0, 0, 11)); // AudioCategory_Media
                MasterGain(masterGain);
            }
            ReleaseSource();
            var wave = new Wave
            {
                Tag = 1, Channels = (ushort)audio.Channels, Hz = (uint)audio.Hz, Bits = 16,
                Align = (ushort)audio.Align, Average = (uint)(audio.Hz * audio.Align)
            };
            Check(Method<Source>(engine, 5)(engine, out voice, wave, 0, 2, 0, 0, 0));
            query = Method<GetState>(voice, 25);
            first = firstFrame;
            last = audio.Frames;
            Rate(rate);
        }
        public void Start(Clip audio, int firstFrame, double rate)
        {
            Setup(audio,firstFrame,rate);
            var submit = Method<Submit>(voice, 21);
            foreach (var item in audio.Playback813(firstFrame,rate))
            {
                var handle = GCHandle.Alloc(item.Block, GCHandleType.Pinned);
                pins[count++] = handle;
                var data = new AudioBuffer
                {
                    Data = handle.AddrOfPinnedObject() + item.Offset,
                    Bytes = (uint)item.Count,
                    Flags = item.End ? 0x40u : 0
                };
                Check(submit(voice, data, 0));
            }
            Check(Method<Play>(voice, 19)(voice, 0, 0));
        }

        public long Position
        {
            get
            {
                query!(voice, out State state, 0);
                return state.Queued == 0 ? last : first + (long)state.Played;
            }
        }

        public void Rate(double rate) => Check(Method<Frequency>(voice, 26)(voice, (float)rate, 0));

        void ReleaseSource()
        {
            ReleasePulses();
            if (voice != 0)
            {
                Method<Destroy>(voice, 18)(voice); // synchronous stop before unpinning
                voice = 0;
                query = null;
            }
            while (count > 0) pins[--count].Free();
        }

        void Release()
        {
            ReleaseSource();
            if (master != 0) { Method<Destroy>(master, 18)(master); master = 0; }
            if (engine != 0) { Marshal.Release(engine); engine = 0; }
        }

        public void Dispose()
        {
            Release();
            GC.SuppressFinalize(this);
        }

        ~NativeOutput()
        {
            try { Release(); } catch (Exception) { }
        }
    }
}
