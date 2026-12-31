namespace AStudio;

internal sealed partial class DeskPrefs
{
    // A window may be closed without saving. A complete key map is validated
    // before publishing so swaps and explicit unbinding use one generation.
    internal sealed class BindingDraft
    {
        readonly DeskPrefs owner;
        readonly InputRouter router;
        readonly ImmutableDictionary<string,Chord?> initial;
        readonly int generation;
        readonly EditBindings draft;
        internal ImmutableDictionary<string,Chord?> Keys=>draft.Snapshot;
        internal bool ReadOnly {get;}
        internal int Changes=>initial.Count(k=>k.Value!=Keys[k.Key]);

        internal BindingDraft(DeskPrefs owner,InputRouter router){
            lock(owner.gate){
                if(owner.loaded==null||!ReferenceEquals(owner.active,router))
                    throw new ChartEditException("STALE","当前文档已切换，请重新打开键位设置");
                this.owner=owner;
                this.router=router;
                generation=owner.Generation;
                ReadOnly=owner.ReadOnly;
                initial=router.Keys;
                draft=new EditBindings(Host,initial);
            }
        }
        internal static Chord? Default(string id)=>Defaults813[id];
        internal string? Conflict(string id,Chord? chord)=>
            chord.HasValue?Keys.FirstOrDefault(k=>k.Key!=id&&k.Value==chord).Key:null;
        internal void Assign(string id,Chord? chord,bool replace=false){
            if(ReadOnly)throw new ChartEditException("LOCKED","当前设置只读");
            if(chord is {} c&&Host.Contains(c))throw new ChartEditException("HOST_KEY","此键已用于保存或导出");
            draft.Change(id,chord,replace);
        }
        internal void Defaults(){
            if(ReadOnly)throw new ChartEditException("LOCKED","当前设置只读");
            draft.Reset();
            draft.Change("selection.mirror",MirrorKey813);
        }
        internal void Apply(){
            lock(owner.gate){
                var (doc,_)=owner.Current(router);
                if(owner.Generation!=generation||router.Keys!=initial)
                    throw new ChartEditException("STALE","设置已变化，请重新打开键位设置");
                if(Changes==0)return;
                var validated=InputRouter.WithBindings(doc,Host,Keys);
                owner.Publish(router,Preferences.Capture(validated,owner.Brush,owner.Width,owner.Divisions));
                // Only this dispatcher owns the router. All assignments below
                // were preflighted together by WithBindings against the host.
                var edits=Keys.Where(k=>k.Value!=initial[k.Key]).ToArray();
                foreach(var k in edits)router.Bind(k.Key,null);
                foreach(var k in edits)if(k.Value.HasValue)router.Bind(k.Key,k.Value);
            }
        }
    }
}
