using Avalonia.Controls;
using Avalonia.Input;

namespace AStudio;

internal sealed partial class DesktopWindow
{
    const string PlayBack="transport.return",PlayPause="transport.pause";
    readonly HashSet<Key> heldTransport=[],heldRoadCommands=[];
    bool TransportHeld=>heldTransport.Count!=0;
    bool cardKeyboardNavigation;
    readonly record struct PlayMark(RevisionKey Frame,double Tick,double? FlatOrigin,double Span);
    PlayMark? startMark;
    double entryTick;
    bool dividerReported;
    string PlayHint(string id)=>DeskBindingWindow.Format(session.Router.Keys[id]);
    void RememberStart(PerspectiveData data,double at){
        // A speed change restarts the clock but keeps the same take.
        if(Rolling)return;
        startMark=new(data.Frame.Key,at,ViewingRoad?null:session.Origin,session.Range);
    }
    void BackToStart(){
        if(!Rolling)return;
        var saved=startMark;
        if(saved is not {} point||point.Frame!=session.Doc.View.Key){PauseRoad();return;}
        var keepSlice110=seedR3;
        var keepJoined=joinedR6;
        SeekRoad(point.Tick);
        if(keepSlice110 is {} seed&&seed.Tick>=road.Plane.Start&&seed.Tick<=road.Plane.Far&&sliceTick==null){
            seedR3=seed;joinedR6=keepJoined;sliceTick=seed.Tick;RefreshRoad();
        }
        if(!ViewingRoad&&point.FlatOrigin is {} origin&&session.Range==point.Span&&
           origin<=point.Tick&&point.Tick<=origin+session.Range){
            session.Origin=origin;
            FlatMark(point.Tick,false);
        }
        startMark=null;
    }
    bool CardCanPlay(KeyEventArgs e,Chord chord){
        if(coords110 is null or {Input:{Place:true}}||!coordCard110.IsKeyboardFocusWithin||
           e.Source!=FocusManager?.GetFocusedElement())return false;
        if(e.Source is not TextBox field)return e.Source is Button or ComboBox;
        // These fields accept numbers only. Never consume digits, caret movement,
        // deletion, Enter, AltGr or the text editor's own clipboard and undo keys.
        if(!values110.Contains(field)&&field.Name!="crushIntervalR8")return false;
        if(chord.Ctrl&&(chord.Alt||e.Key is Key.A or Key.C or Key.V or Key.X or Key.Y or Key.Z))return false;
        return chord.Main.Length==1||e.Key is Key.Space or Key.F10 or Key.F11 or Key.F12;
    }
    bool PlaybackKey(KeyEventArgs e,bool fromCoordinates=false){
        if(heldTransport.Contains(e.Key))return true;
        if(!IsActive||keys.Composing||!fromCoordinates&&e.Source!=(ViewingRoad?road:(Control)canvas)||
            delayInput.IsKeyboardFocusWithin||dividerPicker.IsKeyboardFocusWithin||
            dividerPicker.IsDropDownOpen||!DeskKeys.TryChord(e,out var chord))return false;
        var list=session.Router.Keys;
        bool back=list[PlayBack]==chord;
        if(!back&&list[PlayPause]!=chord)return false;
        if(fromCoordinates&&!CardCanPlay(e,chord))return false;
        if(keys.TakeRepeat())return true;
        if(!heldTransport.Add(e.Key)||heldTransport.Count>1)return true;
        Safe(()=>{
            if((RoadCaptured&&!ChoosingWheel&&(!NoteDragR2||StretchingEnd))||session.Router.Captured||overview.Dragging||canvas.WheelEngaged||
               session.Viewing!=null||session.Router.Control.Pattern!=null||patternBar?.IsVisible==true)return;
            if(Rolling&&back)BackToStart();
            else TransportAction("stage-play");
        });
        return true;
    }
}
