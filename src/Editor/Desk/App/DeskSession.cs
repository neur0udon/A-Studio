namespace AStudio;
internal sealed partial class DeskSession
{
    readonly DeskStore store;
    internal M11.Timing? OverrideTiming81{get;set;}
    internal NoteScroll813? OverrideScroll813{get;set;}
    internal int? ProjectOffset813{get;set;}
    readonly DeskPrefs prefs;
    readonly Dictionary<string,(double Origin,double Range)> views=new();
    internal Document Doc {get;private set;}=null!;
    internal string Track {get;private set;}="";
    internal InputRouter Router {get;private set;}=null!;
    internal double Origin {get;set;}
    internal double Range {get;set;}
    internal int Width=>prefs.Width;
    internal bool HasUnsaved=>store.HasUnsaved;
    internal bool StorageFault{get;set;}
    internal int Divisions=>prefs.Divisions;
    internal Variant Kind=>prefs.Brush;
    internal bool BrushUnavailable=>!Doc.View.NativeLayers&&Kind is Variant.Tap or Variant.AirUC;
    (RevisionKey Key,ChartPoint Point)? cursor;
    internal ChartPoint? Cursor {
        get=>cursor is {} c&&c.Key==Doc.View.Key?c.Point:null;
        set=>cursor=value is {} p?(Doc.View.Key,p):null;
    }
    internal event Action<string,bool>? Signal;
    internal void Notify(string message)=>Signal?.Invoke(message,false);
    internal void Error(Exception e)=>Signal?.Invoke(e.Message,true);
    internal DeskSession(DeskStore store,DeskPrefs prefs):this(store,prefs,"B"){}
    internal DeskSession(DeskStore store,DeskPrefs prefs,string firstTrack){
        this.store=store;this.prefs=prefs;Switch(firstTrack);
    }
    static double InitialTick(string id,Frame frame){
        if(!DeskSeeds.IsCopy(id))return id=="B"?15360d:13440d;
        long tick=frame.Items.Where(i=>i.Reference!=null).Select(i=>i.Tick)
            .DefaultIfEmpty(frame.Items.Select(i=>i.Tick).DefaultIfEmpty(0).Min()).Min();
        return Math.Max(0,tick-480d);
    }
    internal void Switch(string layout)=>PrepareSwitch(layout,store.Open(layout))();
    internal Action PrepareSwitch(string layout,Document next){
        var pending=prefs.Stage(next);
        var route=pending.State.Router;
        var initial=(InitialTick(layout,next.View),3840d);
        if(store.AllowInbox)initial=OpeningView.Read(layout,next.View,initial);
        route.ReadingHistory=()=>ReferenceEquals(route,Router)&&Viewing!=null;
        route.PasteWindow=()=>(Origin,Origin+Range);
        route.ExactPastePin=()=>ReferenceEquals(route,Router)?TypedPaste:null;
        // Only retire an existing router after its replacement is ready.
        return ()=>{
            if(Doc!=null)views[Track]=(Origin,Range);
            prefs.Activate(pending);
            Doc=next;Router=route;Cursor=null;Track=layout;OverrideTiming81=null;OverrideScroll813=null;ProjectOffset813=null;
            guideView=null;FinishEntry(true);pin=null;ClearLocation();index=null;
            (Origin,Range)=views.GetValueOrDefault(layout,initial);
            ChangedDocument?.Invoke();
        };
    }
}
