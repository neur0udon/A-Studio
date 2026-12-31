using Avalonia.Controls;

namespace AStudio;

// The cursor follows the chart's transport, never the rendered frames or the song offset.
internal sealed class HitFeedback
{
    internal bool Enabled { get; private set; }
    internal long Fired { get; private set; }
    internal long LastHit { get; private set; } = -1;
    internal int LastChord {get;private set;}
    internal float LastGain=>DeskAudio.ChordGain(LastChord);
    int next,extra;
    double previous;
    RevisionKey? key;
    readonly PriorityQueue<CrushVoiceR8,long> crush=new();

    internal void Reset(){ key = null; next = 0; crush.Clear(); }

    // After a long UI stall the bus would otherwise timestamp an entire
    // backlog as fresh hits. Preserve chords on the new boundary itself.
    internal void DiscardBefore813(PerspectiveData data,double earliest){
        if(Enabled&&key==data.Frame.Key&&earliest>previous)Align(data,earliest,true);
    }

    // On unmute during playback, consume the current instant without playing it again.
    internal void Toggle(DeskAudio audio, PerspectiveData? data, double tick, bool playing)
    {
        audio.EndHits();
        Enabled=!Enabled&&audio.WarmAnswers();
        Reset();
        if(Enabled&&playing&&data!=null) Align(data,tick,false);
    }

    void Align(PerspectiveData data,double at,bool include)
    {
        int lo=0,hi=data.ByTime.Length;
        while(lo<hi){
            int middle=lo+(hi-lo)/2;
            long t=data.Frame.Items[data.ByTime[middle]].Tick;
            if(t<at||(!include&&t==at))lo=middle+1;
            else hi=middle;
        }
        next=lo;
        lo=0;hi=data.ExtraTicks.Length;
        while(lo<hi){
            int middle=lo+(hi-lo)/2;
            long t=data.ExtraTicks[middle];
            if(t<at||(!include&&t==at))lo=middle+1;else hi=middle;
        }
        extra=lo;
        AlignCrush(data,at,include);
        previous=at;
        key=data.Frame.Key;
    }

    void AlignCrush(PerspectiveData data,double at,bool include){
        crush.Clear();
        foreach(var voice in data.CrushVoicesR8){
            long tick=voice.Clock.AtOrAfter(at,include);
            if(tick!=long.MaxValue)crush.Enqueue(voice,tick);
        }
    }

    // Only a delayed frame can overrun the answer ring. Walk backwards
    // from each last due pulse, counting simultaneous voices as one chord.
    // This bounds catch-up even across years of single-tick intervals.
    void TrimCrush(PerspectiveData data,double now){
        const int capacity=128;
        if(!crush.TryPeek(out _,out long earliest)||now-earliest<capacity)return;
        var late=new PriorityQueue<(long First,uint Step),long>();
        foreach(var (voice,first) in crush.UnorderedItems){
            if(first>now)continue;
            long end=(long)Math.Min(now,voice.Clock.End);
            uint step=voice.Clock.Interval;
            long last=end-(end-first)%step;
            late.Enqueue((first,step),-last);
        }
        for(int n=1;late.TryPeek(out _,out long keyTime);n++){
            long tick=-keyTime;
            if(n==capacity){AlignCrush(data,tick,true);return;}
            while(late.TryPeek(out var run,out long keyNext)&&keyNext==keyTime){
                late.Dequeue();
                if(tick-run.Step>=run.First)late.Enqueue(run,keyTime+run.Step);
            }
        }
    }

    // Imported Air Slide ST and EN are explicit Actions. BG is the
    // silent start of the line, LC/CC its handles, and EX a plain end.
    static bool NativeVoice(M11.Kind kind,string role)=>kind switch{
        M11.Kind.AirSlide=>role is "ST" or "EN",
        // EditableMargreteR8 maps these two Slide roles to silent guides.
        M11.Kind.Slide=>role is not ("CC" or "LC" or "EX"),
        _=>role!="CC"
    };

    internal bool Step(DeskAudio audio,PerspectiveData data,double now,bool starting)
    {
        if(!Enabled||!double.IsFinite(now))return true;
        if(audio.AnswerFault){audio.EndHits();Enabled=false;Reset();return false;}
        // Q resumes exactly where we stopped. Space + return and explicit seeking reset the cursor.
        if(key!=data.Frame.Key || now<previous || (starting&&now!=previous))
            Align(data,now,starting);
        TrimCrush(data,now);
        previous=now;
        var notes=data.ByTime;
        var added=data.ExtraTicks;
        while(next<notes.Length||extra<added.Length||crush.Count!=0){
            long tick=Math.Min(next<notes.Length?data.Frame.Items[notes[next]].Tick:long.MaxValue,
                               extra<added.Length?added[extra]:long.MaxValue);
            long pulse=crush.TryPeek(out _,out long queued)?queued:long.MaxValue;
            tick=Math.Min(tick,pulse);
            if(tick>now)break;
            int voices=extra<added.Length&&added[extra]==tick?data.ExtraVoices109[extra++]:0;
            while(next<notes.Length&&data.Frame.Items[notes[next]].Tick==tick){
                int index=notes[next++];
                var sound=data.Chart!.Physical[index];
                if(!data.CrushRowsR8.Contains(index)&&NativeVoice(sound.Kind,sound.Role))voices++;
            }
            if(tick==pulse){
                while(crush.TryPeek(out var voice,out long hit)&&hit==tick){
                    crush.Dequeue();
                    voices+=voice.Voices;
                    long following=hit+voice.Clock.Interval;
                    if(following<=voice.Clock.End)crush.Enqueue(voice,following);
                }
            }
            if(voices==0)continue;
            voices=data.Combo.AudibleVoices92(tick,voices);
            if(!audio.Strike(voices)){
                audio.EndHits();
                Enabled=false;
                Reset();
                return false;
            }
            LastChord=voices;LastHit=tick;Fired++;
        }
        return true;
    }
}

internal sealed partial class DesktopWindow
{
    readonly HitFeedback hits=new();
    void PaintHitButton(){
        var b=buttons["hit-sound"];
        b.Content=hits.Enabled?"按键音 开":"按键音 关";
        b.Background=hits.Enabled?Mint:ButtonBlue;
        b.Foreground=hits.Enabled?Ink:Text;
        Avalonia.Automation.AutomationProperties.SetName(b,hits.Enabled?"关闭播放按键音":"开启播放按键音");
    }
    void HitFrame(PerspectiveData data,double tick,bool starting){
        if(!hits.Step(audio,data,tick,starting)){
            PaintHitButton();
            TransportWarning("按键音输出不可用，已关闭按键音。可点按钮重试。");
        }
    }
}

internal sealed partial class DeskAudio
{
    // A separate pulse voice cannot change track position, song volume, decoded bytes or delay.
    static readonly Lazy<Clip> click=new(CreateClick);
    static Clip CreateClick()
    {
        // Synthesize a short, non-musical percussive tick at the output sample rate.
        byte[] pcm=new byte[2*2400];
        uint state=641;
        for(int i=0;i<pcm.Length/2;i++){
            double t=i/48000.0;
            state=unchecked(state*1664525+1013904223);
            double attack=Math.Min(1,i/9.0);
            double noise=((state>>8)/8388608.0-1)*Math.Exp(-760*t);
            double body=Math.Sin(2*Math.PI*(1460*t+0.58*(1-Math.Exp(-490*t))))*Math.Exp(-193*t);
            double snap=Math.Sin(2*Math.PI*3530*t)*Math.Exp(-464*t);
            short v=(short)(attack*(noise*6500+body*15000+snap*7400));
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i*2,2),v);
        }
        return Clip.SingleBlock(48000,pcm);
    }

    // Only this consumer touches the answer device. Its queue lock is never
    // held across device calls, PCM loading, or a wait for the next event.
    sealed class AnswerBus
    {
        readonly Func<IOutput> create;
        readonly object inbox = new();
        readonly AutoResetEvent signal = new(false);
        readonly Thread consumer;
        readonly record struct Hit(int Notes, long At);
        readonly Hit[] ring = new Hit[128];
        int head, count;
        long epoch;
        bool active, closing;
        float targetGain;
        volatile bool failed;
        internal bool Failed => failed;
        internal AnswerBus(Func<IOutput> create, float gain)
        {
            this.create=create;
            targetGain=gain;
            consumer=new Thread(Consume){IsBackground=true,Name="A Studio · answer output"};
            try { consumer.Start(); } catch { signal.Dispose();throw; }
        }
        // Coalesce slider/typing changes without invalidating any queued notes.
        internal void SetGain(float gain)
        {
            lock(inbox){
                if(closing||targetGain==gain)return;
                targetGain=gain;
                if(active)signal.Set();
            }
        }
        internal void Change(bool enable)
        {
            lock(inbox){
                if(closing)return;
                failed=false;
                active=enable;
                Invalidate();
            }
        }
        internal void Cut()
        {
            lock(inbox){
                if(!closing&&active)Invalidate();
            }
        }
        void Invalidate()
        {
            Interlocked.Increment(ref epoch);
            head=count=0;
            signal.Set();
        }
        internal bool Post(int notes)
        {
            lock(inbox){
                if(failed||closing||!active)return false;
                // Bounded even across a stalled endpoint: never block the
                // editor, and keep the newest hits instead of an old backlog.
                if(count==ring.Length){head=(head+1)%ring.Length;count--;}
                ring[(head+count)%ring.Length]=new(notes,System.Diagnostics.Stopwatch.GetTimestamp());
                if(++count==1)signal.Set();
                return true;
            }
        }
        internal void Close()
        {
            lock(inbox){
                if(closing)return;
                closing=true;
                active=false;
                Invalidate();
            }
        }
        void Consume()
        {
            IOutput? speaker=null;
            long sequence=0;
            float appliedGain=1;
            void Release(){
                var old=speaker;speaker=null;
                try{old?.Dispose();}catch(Exception){ }
            }
            try{
                while(true){
                    Hit hit=default;
                    bool restart,enable;
                    float gain;
                    lock(inbox){
                        if(closing)return;
                        restart=sequence!=epoch;
                        sequence=epoch;
                        enable=active;
                        gain=targetGain;
                        if(!restart&&enable&&count>0){
                            long now=System.Diagnostics.Stopwatch.GetTimestamp();
                            // Do not replay a burst of late clicks after an audio driver stall.
                            while(count>1&&System.Diagnostics.Stopwatch.GetElapsedTime(ring[head].At,now).TotalMilliseconds>80){
                                head=(head+1)%ring.Length;count--;
                            }
                            hit=ring[head];
                            head=(head+1)%ring.Length;count--;
                        }
                    }
                    if(!restart&&hit.Notes==0&&(!enable||appliedGain==gain)){signal.WaitOne();continue;}
                    try{
                        if(!enable){Release();continue;}
                        var sample=click.Value;
                        if(sequence!=Volatile.Read(ref epoch))continue;
                        if(restart||appliedGain!=gain){
                            speaker??=create();
                            speaker.MasterGain(gain);
                            appliedGain=gain;
                        }
                        if(restart){
                            if(sequence!=Volatile.Read(ref epoch))continue;
                            if(speaker is NativeOutput device)device.Rearm(sample);
                            continue;
                        }
                        if(hit.Notes==0||sequence!=Volatile.Read(ref epoch))continue;
                        if(speaker is NativeOutput native)native.Pulse(sample,hit.Notes);
                        else speaker!.Start(sample,0,1);
                    }catch(Exception){
                        lock(inbox){
                            if(!closing&&epoch==sequence){
                                active=false;failed=true;head=count=0;
                            }
                        }
                        Release();
                    }
                }
            }finally{
                Release();signal.Dispose();
            }
        }
    }
    AnswerBus? answers;
    internal bool AnswerFault=>answers?.Failed==true;
    internal bool WarmAnswers()
    {
        lock(gate){
            if(disposed)return false;
            try{
                answers??=new AnswerBus(create,(float)hitVolume81);
                answers.Change(true);
                return true;
            }catch(Exception){return false;}
        }
    }
    internal bool Strike(int notes=1)=>notes>0&&answers?.Post(notes)==true;
    internal void EndHits()=>answers?.Change(false);
    void CutHits()=>answers?.Cut();
    void CloseHits()=>answers?.Close();

    sealed partial class NativeOutput
    {
        internal void Rearm(Clip sample){
            if(voice!=0&&(count!=1||!ReferenceEquals(pins[0].Target,sample.Blocks[0])))ReleaseSource();
            // Keep the mastering voice and idle sources on pause. If a note is still
            // ringing, interrupt it here, off the UI thread, before accepting a new take.
            if(voice!=0){
                foreach(var src in answers){
                    if(src==0)continue;
                    query!(src,out State state,0x100);
                    if(state.Queued!=0){ReleaseSource();break;}
                }
            }
            Prime(sample);
        }
    }

    // One PCM attack per tick. A single is +1.94 dB, two notes reach 1.50
    // and four reach 1.70. More simultaneous notes approach 2 monotonically.
    internal static float ChordGain(int count)=>count<=0?0:2f-1.5f/(count+1f);
    internal static float TailScale92(float active,float incoming)=>
        active+incoming<=6f?1f:(6f-incoming)/active;
    sealed partial class NativeOutput
    {
        const int Limit=8;
        readonly nint[] answers=new nint[Limit];
        readonly float[] levels=new float[Limit];
        readonly long[] usage=new long[Limit];
        long serial;
        Submit? send;
        delegate int SetVolume(nint src,float level,uint operation);
        SetVolume? volume;

        void ReleasePulses(){
            // Slot zero is owned by the standard source lifecycle.
            for(int i=1;i<answers.Length;i++){
                var src=answers[i];
                if(src!=0)Method<Destroy>(src,18)(src);
            }
            Array.Clear(answers);Array.Clear(levels);Array.Clear(usage);
            send=null;volume=null;serial=0;
        }
        nint SourceFor(Clip clip){
            var info=new Wave{
                Tag=1,Channels=(ushort)clip.Channels,Hz=(uint)clip.Hz,Bits=16,
                Align=(ushort)clip.Align,Average=(uint)(clip.Hz*clip.Align)
            };
            Check(Method<Source>(engine,5)(engine,out var fresh,info,0,2,0,0,0));
            try{Check(Method<Play>(fresh,19)(fresh,0,0));}
            catch{Method<Destroy>(fresh,18)(fresh);throw;}
            return fresh;
        }
        internal void Prime(Clip clip){
            if(ForceSilent)throw new InvalidOperationException("Output disabled");
            if(clip.Blocks.Count!=1)throw new InvalidOperationException("Missing click");
            if(voice==0){
                // No PCM is submitted on enable, and no engine or delegate is
                // constructed on the first crossing of the judgment line.
                Setup(clip,0,1);
                pins[count]=System.Runtime.InteropServices.GCHandle.Alloc(clip.Blocks[0],System.Runtime.InteropServices.GCHandleType.Pinned);
                count++;
                answers[0]=voice;
                send=Method<Submit>(voice,21);
                volume=Method<SetVolume>(voice,12);
                Check(Method<Play>(voice,19)(voice,0,0));
                for(int i=1;i<Limit;i++)answers[i]=SourceFor(clip);
            }
            if(count!=1||answers[0]!=voice||!ReferenceEquals(pins[0].Target,clip.Blocks[0]))
                throw new InvalidOperationException("Unexpected answer voice");
        }
        internal void Pulse(Clip clip,int notes=1){
            Prime(clip);
            int slot=-1,oldest=0;
            float active=0;
            for(int i=0;i<Limit;i++){
                // No sample counter required for a transient.
                query!(answers[i],out State state,0x100);
                if(state.Queued==0){
                    if(slot<0)slot=i;
                    levels[i]=0;
                }else{
                    if(usage[i]<usage[oldest])oldest=i;
                    active+=levels[i];
                }
            }
            if(slot<0){
                // Extreme backlog only. Recycle the oldest actual tail,
                // including the first voice, never queue behind it.
                slot=oldest;
                active-=levels[slot];levels[slot]=0;
                Method<Destroy>(answers[slot],18)(answers[slot]);answers[slot]=0;
                if(slot==0)voice=0;
                var fresh=SourceFor(clip);
                answers[slot]=fresh;
                if(slot==0)voice=fresh;
            }
            float gain=ChordGain(notes);
            // The pulse peaks at 4056. Even if all tails align, the hit bus
            // stays below 6 * 4056 / 32768, leaving room for the backing track.
            float scale=TailScale92(active,gain);
            if(scale<1){
                for(int i=0;i<Limit;i++)if(levels[i]>0){
                    levels[i]*=scale;Check(volume!(answers[i],levels[i],0));
                }
            }
            var ready=answers[slot];
            Check(volume!(ready,gain,0));
            var buffer=new AudioBuffer{Data=pins[0].AddrOfPinnedObject(),Bytes=(uint)clip.Length,Flags=0x40u};
            Check(send!(ready,buffer,0));
            usage[slot]=++serial;levels[slot]=gain;
        }
    }
}
