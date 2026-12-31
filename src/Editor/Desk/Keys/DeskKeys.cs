using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
namespace AStudio;

// The adapter owns no window focus or shortcuts outside this one window.
// A router and its issued token always travel together through key-up.
internal sealed class DeskKeys
{
    readonly record struct Context(Document Doc,InputRouter Router,ChartPoint? Cursor);
    readonly record struct Press(InputRouter Router,Chord Chord,long Token,bool Nudge);
    readonly Func<Context> current;
    readonly Action<string> invoke,notify;
    internal event Action<string>? Accepted;
    readonly Action<Exception> error;
    const KeyModifiers ExportModifiers=KeyModifiers.Control|KeyModifiers.Shift;
    readonly Dictionary<Key,Press> down=[];
    readonly HashSet<Key> interrupted=[];
    Window? window;
    bool composing;
    internal bool Composing=>composing;
    bool? nativeRepeat;

    internal DeskKeys(DeskSession session,Action<string> invoke)
        :this(()=>new(session.Doc,session.Router,session.Cursor),invoke,
            text=>session.Notify(text),e=>session.Error(e)) {}

    DeskKeys(Func<Context> current,Action<string> invoke,Action<string> notify,Action<Exception> error){
        this.current=current;
        this.invoke=invoke;
        this.notify=notify;
        this.error=error;
    }

    static bool Editor(object? source){
        static bool OwnsKeys(object? item)=>item is TextBox or ComboBox or Slider or MenuItem or NumericUpDown;
        return OwnsKeys(source) || source is Control c && c.GetVisualAncestors().Any(OwnsKeys);
    }

    // WM_KEYDOWN's previous-state flag distinguishes a genuinely new press from
    // a key held while the window was inactive. Do not handle the native event.
    internal void Attach(Window owner){
        if(window==owner)return;
        if(window!=null)throw new InvalidOperationException("键盘适配器已经绑定窗口");
        window=owner;
        owner.Deactivated+=(_,_)=>{composing=false;Cancel();};
        owner.GotFocus+=(_,e)=>{if(Editor(e.Source))CancelForEditor();};
        if(OperatingSystem.IsWindows()){
            Win32Properties.AddWndProcHookCallback(owner,(IntPtr hwnd,uint msg,IntPtr wp,IntPtr lp,ref bool handled)=>{
                if(msg is 0x100 or 0x104)nativeRepeat=(lp.ToInt64()&(1L<<30))!=0;
                if(msg==0x10D){composing=true;CancelForEditor();}
                if(msg==0x10E)composing=false;
                return IntPtr.Zero;
            });
        }
    }

    static string Name(Key key)=>key switch {
        Key.Enter=>"Enter",Key.PageUp=>"PageUp",Key.PageDown=>"PageDown",
        _=>key.ToString()
    };
    internal static bool TryChord(KeyEventArgs e,out Chord chord){
        var mods=e.KeyModifiers;
        chord=new Chord(Name(e.Key),mods.HasFlag(KeyModifiers.Control),
            mods.HasFlag(KeyModifiers.Shift),mods.HasFlag(KeyModifiers.Alt));
        return !HasForeignModifiers(mods);
    }
    internal bool TakeRepeat(){
        bool held=nativeRepeat==true;
        nativeRepeat=null;return held;
    }
    internal static bool IsHost(KeyEventArgs e)=>Host(e.Key,e.KeyModifiers)!=null;
    static string? Host(Key key,KeyModifiers mods)=> (key,mods) switch {
        (Key.S,KeyModifiers.Control)=>"save",
        (Key.S,ExportModifiers)=>"export",
        (Key.F8,KeyModifiers.None)=>"export",
        _=>null
    };
    static bool HasForeignModifiers(KeyModifiers mods)=>
        (mods&~(KeyModifiers.Control|KeyModifiers.Shift|KeyModifiers.Alt))!=0;

    internal bool Filtered(KeyEventArgs e){
        if(e.Handled||composing||window is {IsActive:false})return true;
        var focused=window?.FocusManager?.GetFocusedElement();
        if(Editor(e.Source)||Editor(focused))return true;
        return e.Key is Key.Space or Key.Enter && (focused is Button or CheckBox || e.Source is Button or CheckBox);
    }

    static void Abandon(Press press){
        if(press.Token==0)return;
        if(press.Nudge)press.Router.Cancel();
        press.Router.KeyUp(press.Chord.Main,press.Token);
    }
    internal bool CanCancel(KeyEventArgs e)=>
        e.Key==Key.Escape&&e.KeyModifiers==KeyModifiers.None&&!Filtered(e);
    void CancelForEditor(){
        bool refresh=down.Values.Any(p=>p.Nudge&&p.Router.Captured);
        Cancel();
        if(refresh)notify("已取消按键微调，选区未变。");
    }
    internal void Cancel(){
        nativeRepeat=null;
        foreach(var (key,press) in down){
            interrupted.Add(key);
            Abandon(press);
        }
        down.Clear();
    }
    internal bool Down(KeyEventArgs e){
        var repeat=nativeRepeat;
        nativeRepeat=null;
        try{
            if(Filtered(e)){
                CancelForEditor();
                interrupted.Add(e.Key);
                return false;
            }
            return Begin(e.Key,e.KeyModifiers,repeat);
        }catch(Exception ex){
            Cancel();interrupted.Add(e.Key);
            error(ex);return true;
        }
    }

    bool Begin(Key key,KeyModifiers mods,bool? repeat){
        if(repeat==false){
            // A release outside our window may never have arrived.
            interrupted.Remove(key);
            if(down.Remove(key,out var old))Abandon(old);
        }
        if(interrupted.Contains(key))return false;
        var binding=current();
        var router=binding.Router;
        if(down.Values.Any(press=>press.Router!=router))Cancel();
        if(interrupted.Contains(key))return false;
        var chord=new Chord(Name(key),mods.HasFlag(KeyModifiers.Control),
            mods.HasFlag(KeyModifiers.Shift),mods.HasFlag(KeyModifiers.Alt));
        var rev=binding.Doc.View.Key;
        if(down.TryGetValue(key,out var held)){
            if(held.Nudge&&held.Chord==chord&&!HasForeignModifiers(mods))
                router.KeyRepeat(rev,chord,held.Token);
            return true;
        }
        if(repeat==true||HasForeignModifiers(mods))return false;
        if(Host(key,mods) is {} command){
            if(router.Status(rev,"tools.select").Code=="FOCUS")return false;
            down[key]=new(router,chord,0,false);
            if(router.Captured||!router.Control.Preview.IsEmpty)
                notify("请先完成或取消当前预览");
            else invoke(command);
            return true;
        }
        if(key==Key.Escape&&mods!=KeyModifiers.None)return false;
        string? id=router.Keys.FirstOrDefault(p=>p.Value==chord).Key;
        if(id==null&&key!=Key.Escape)return false;
        if(DeskCommands.PendingHistory(router,id)){
            if(router.Status(rev,"tools.select").Code=="FOCUS")return false;
            // Consume through key-up without issuing a router token or Accepted.
            down[key]=new(router,chord,0,false);
            notify(DeskCommands.ResolvePattern);
            return true;
        }
        if(id=="selection.clear"&&router.Control.Selection.IsEmpty&&router.Status(rev,id).Enabled){
            down[key]=new(router,chord,0,false);
            notify("当前没有选中物件。");
            return true;
        }
        if(id=="selection.paste"){
            if(binding.Cursor is not {} cursor){
                down[key]=new(router,chord,0,false);
                notify("请先在谱面指定粘贴锚点");
                return true;
            }
            router.Anchor(cursor);
        }
        if(!router.KeyDown(rev,chord,out var token)){
            if(id==null)return false;
            var status=router.Status(rev,id);
            if(status.Code=="FOCUS")return false;
            if(!status.Enabled)notify(id=="selection.paste"?DeskCommands.Message(status.Code,status.Reason):status.Reason);
            // A held but initially disabled command cannot become a new edit
            // if availability changes before its matching key-up.
            down[key]=new(router,chord,0,false);
            return true;
        }
        down[key]=new(router,chord,token,id?.StartsWith("nudge.",StringComparison.Ordinal)==true);
        if(id!=null&&DeskCommands.Feedback(id)!=null)Accepted?.Invoke(id);
        return true;
    }

    internal bool Up(KeyEventArgs e){
        nativeRepeat=null;
        interrupted.Remove(e.Key);
        if(!down.Remove(e.Key,out var press))return false;
        try{
            if(Filtered(e)||current().Router!=press.Router){
                Abandon(press);
                return false;
            }
            if(press.Token!=0)press.Router.KeyUp(press.Chord.Main,press.Token);
            return true;
        }catch(Exception ex){
            press.Router.Cancel();
            error(ex);
            return true;
        }
    }

    internal static void Test(string directory){
        LabFiles.GuardFolder(directory);
        int checks=0;
        void Need(bool ok){if(!ok)throw new InvalidDataException($"键盘路由第 {checks+1} 项失败");checks++;}
        foreach(string layout in new[]{"B","T","G"}){
            var doc=new Document(LabFiles.Source(layout));
            var router=new InputRouter(doc);
            var commands=new List<string>();
            var notices=new List<string>();
            var errors=new List<Exception>();
            ChartPoint? cursor=null;
            var keys=new DeskKeys(()=>new(doc,router,cursor),commands.Add,notices.Add,errors.Add);
            bool D(Key key,KeyModifiers mods=KeyModifiers.None)=>keys.Down(new(){Key=key,KeyModifiers=mods});
            bool U(Key key)=>keys.Up(new(){Key=key});
            const KeyModifiers ctrl=KeyModifiers.Control;
            foreach(var (key,mods) in new[]{(Key.S,ctrl),(Key.S,ctrl|KeyModifiers.Shift),(Key.F8,KeyModifiers.None)}){
                Need(D(key,mods)&&D(key,mods)&&U(key)&&!U(key));
            }
            foreach(var key in new[]{Key.F1,Key.F2,Key.F3})
                Need(!IsHost(new(){Key=key})&&!D(key)&&!D(key)&&!U(key));
            Need(commands.SequenceEqual(new[]{"save","export","export"}));
            Need(!D(Key.F1,ctrl)&&!D(Key.S)&&!D(Key.S,ctrl|KeyModifiers.Alt));
            router.Context(EditMode.Text);
            Need(!D(Key.F8)&&!D(Key.S,ctrl)&&!D(Key.D2)&&commands.Count==3);
            router.Context(EditMode.Canvas);
            Need(D(Key.D2)&&U(Key.D2)&&router.Tool==EditTool.Place);
            Need(D(Key.D1)&&U(Key.D1)&&router.Tool==EditTool.Select);
            router.Control.Select(2);
            int x=doc.View.Items[2].X;
            Need(D(Key.Left,ctrl)&&D(Key.Left,ctrl)&&router.Captured);
            Need(doc.View.Key.Revision==0&&router.Control.Preview.Single().After!.X==x-2);
            Need(D(Key.S,ctrl)&&U(Key.S)&&commands.Count==3&&notices.Count==1);
            Need(!U(Key.LeftCtrl)&&U(Key.Left)&&doc.View.Key.Revision==1&&doc.View.Items[2].X==x-2);
            Need(D(Key.Z,ctrl)&&D(Key.Z,ctrl)&&U(Key.Z)&&doc.View.Key.Revision==2&&!doc.View.Dirty);
            router.Control.Select(1);
            Need(D(Key.Right,ctrl)&&D(Key.Escape)&&U(Key.Escape)&&U(Key.Right)&&!router.Captured);
            Need(D(Key.Right,ctrl));
            keys.Cancel();
            Need(!D(Key.Right,ctrl)&&!U(Key.Right)&&doc.View.Key.Revision==2&&!router.Captured);
            Need(D(Key.Right,ctrl));
            keys.composing=true;
            Need(!D(Key.F8)&&!U(Key.Right)&&!U(Key.F8));
            keys.composing=false;
            Need(!router.Captured&&commands.Count==3&&doc.View.Key.Revision==2);
            Need(D(Key.Right,ctrl));
            var previous=router;
            router=new InputRouter(doc);
            Need(!U(Key.Right)&&!previous.Captured&&doc.View.Key.Revision==2);
            keys.nativeRepeat=true;
            Need(!D(Key.F8)&&commands.Count==3);
            Need(D(Key.Right,ctrl)&&U(Key.Right)&&doc.View.Key.Revision==2);
            router.Control.Select(1);
            Need(D(Key.C,ctrl)&&U(Key.C));
            Need(D(Key.V,ctrl)&&doc.View.Key.Revision==2);
            cursor=new(24100,2);
            Need(D(Key.V,ctrl)&&U(Key.V)&&doc.View.Key.Revision==2);
            Need(D(Key.V,ctrl)&&U(Key.V)&&doc.View.Key.Revision==3&&doc.View.Items.Last().Tick==24100);
            Need(D(Key.D3)&&U(Key.D3)&&router.Tool==EditTool.Box&&errors.Count==0);
            var ui=router.Control;
            ui.Add(new(Variant.ExUp,30011,0,1));ui.Select(doc.View.Items.Length-1);
            var unchanged=doc.View;
            foreach(var key in new[]{Key.D1,Key.D2,Key.D3,Key.D4,Key.D5})
            foreach(var mode in new[]{TimingMode.ByTick,TimingMode.Copies}){
                var draft=ui.PlanPattern(unchanged.Key,new(1,mode==TimingMode.Copies?1:0,0,4,mode));
                Need(D(key)&&U(key)&&ui.Pattern==null&&doc.View==unchanged);
                bool stale=false;
                try{ui.ConfirmPattern(draft);}catch(ChartEditException ex)when(ex.Code=="STALE"){stale=true;}
                Need(stale&&doc.View==unchanged&&errors.Count==0);
            }
        }
        LabFiles.Write(Path.Combine(directory,"keys.json"),new{verdict="PASS",checks,synthetic=true,gui=false});
    }
}
