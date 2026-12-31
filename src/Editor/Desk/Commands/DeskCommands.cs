using System.Globalization;
namespace AStudio;

// The toolbar, inspector and keyboard address one A04 controller. A command
// never consumes a pointer gesture or falls through after a rejected edit.
internal static partial class DeskCommands
{
    internal const string ResolvePattern="请先应用或取消当前预览。";
    // History has two entry points: inspector commands and bound key chords.
    // A rejected proposal can leave its controls open with no active draft.
    internal static bool PendingHistory(InputRouter router,string? action)=>
        (action is "history.undo" or "history.redo")&&router.Control.Pattern!=null;

    internal static string? ButtonId(string id)=>id switch {
        "select" or "place" or "width" or "erase"=>"tools."+id,
        "box"=>"selection.box",
        "copy" or "paste" or "delete" or "mirror" or "clear"=>"selection."+id,
        "undo" or "redo"=>"history."+id,
        "left" or "right" or "up" or "down"=>"nudge."+id,
        "tools.select" or "tools.place" or "tools.width" or "tools.erase" or
        "selection.box" or "selection.copy" or "selection.paste" or "selection.delete" or
        "selection.mirror" or "selection.clear" or "history.undo" or "history.redo" or
        "nudge.left" or "nudge.right" or "nudge.up" or "nudge.down"=>id,
        _=>null
    };

    internal static string Message(string code,string reason){
        if(reason.Any(ch=>ch is >= '\u3400' and <= '\u9fff'))return reason;
        return code switch {
            "BOUNDS"=>"移动后有物件超出 16 轨或时间范围，请调整位置或宽度。",
            "TYPE" or "KIND"=>"当前短键不支持这个方向。",
            "LANE_OVERLAP"=>"同拍的音符占用了相同轨道，整组选区保持不变。",
            "TARGET" or "STALE"=>"谱面已更新，请重新选择物件。",
            "HISTORY"=>"没有可用的撤销或重做记录。",
            _=>$"本次编辑未能提交（{code}），请检查选区和操作。"
        };
    }

    static void Require(Availability a){
        if(!a.Enabled)throw new ChartEditException(a.Code,Message(a.Code,a.Reason));
    }

    static int Number(string value,int min,int max,string label){
        if(!int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int n)||
            n<min||n>max||n.ToString(CultureInfo.InvariantCulture)!=value)
            throw new ChartEditException("BOUNDS",$"{label}须为 {min} 至 {max} 的整数。");
        return n;
    }

    static Variant Direction(string value){
        if(!Enum.TryParse<Variant>(value,false,out var v)||!Enum.IsDefined(v)||v.ToString()!=value||v is Variant.Tap or Variant.AirUC)
            throw new ChartEditException("TYPE","未识别的方向，请使用当前短键可选的方向。");
        return v;
    }

    // False means that the command belongs to another desktop subsystem.
    // Known commands either succeed or throw ChartEditException with the
    // original reason code. Only the dispatcher decides how to present it.
    internal static bool Execute(InputRouter router,Document doc,string id)=>
        Execute(router,doc,doc.View.Key,id);

    // Asynchronous inspector callbacks should retain their displayed key.
    internal static bool Execute(InputRouter router,Document doc,RevisionKey displayed,string id){
        if(string.IsNullOrEmpty(id))return false;
        var button=ButtonId(id);
        int colon=id.IndexOf(':');
        string op=colon<0?id:id[..colon];
        if(button==null && id!="editable" && !(colon>=0 && op is "width" or "x" or "tick" or "turn" or "select" or "filter"))
            return false;
        if(displayed!=doc.View.Key)throw new ChartEditException("STALE","当前难度或修订已更新，请重新选择。");
        // Verify the router is bound to this document before entering its lock.
        Require(router.Status(displayed,"tools.select"));
        try{
            doc.Exclusive(()=>{
                var frame=doc.View;
                if(frame.Key!=displayed)throw new ChartEditException("STALE","谱面内容已更新，请重新选择。");
                Require(router.Status(displayed,"tools.select"));
                var c=router.Control;
                if(!c.Preview.IsEmpty)throw new ChartEditException("PREVIEW","请先提交或取消预览。");
                if(button!=null){
                    if(PendingHistory(router,button))throw new ChartEditException("PREVIEW",ResolvePattern);
                    Require(router.Status(displayed,button));
                    if(!router.Button(displayed,button))
                        throw new ChartEditException("STALE","编辑状态已更新，请重新选择。");
                    return;
                }
                string value=id[(colon+1)..];
                if(op=="select"){
                    c.SelectAt(displayed,false,Number(value,0,frame.Items.Length-1,"物件编号"));
                    return;
                }
                if(op=="filter"){
                    c.KeepType(displayed,value switch {
                        "tap"=>1,"ex"=>2,"flick"=>3,"damage"=>4,"air"=>7,
                        _=>throw new ChartEditException("TYPE","请选择 TAP、ExTAP、FLICK、DAMAGE 或 AIR UC")
                    });
                    return;
                }
                if(op=="editable"){
                    var chosen=c.Selection;
                    if(chosen.IsEmpty)throw new ChartEditException("EMPTY","请先框选物件。");
                    var writable=chosen.Where(i=>frame.Items[i].Reference!=null).ToArray();
                    if(writable.Length==0)throw new ChartEditException("PROTECTED","当前选区只有只读物件，请重新选择。");
                    c.SelectAt(displayed,false,writable);
                    return;
                }
                Item Anchor(){
                    var selected=c.Selection;
                    if(selected.IsEmpty)throw new ChartEditException("EMPTY","请先选择短键作为锚点。");
                    return frame.Items[selected[0]];
                }
                // Typed coordinates are exact. The router distinguishes pinned and ordinary paste.
                Request request=op switch {
                    "width"=>new(EditKind.Width,Width:Number(value,1,16,"宽度")),
                    "turn"=>new(EditKind.Turn,Kind:Direction(value)),
                    "x"=>new(EditKind.Move,Lanes:Number(value,0,15,"起轨")-Anchor().X),
                    "tick"=>new(EditKind.Move,Ticks:Number(value,0,1_000_000_000,"拍点")-Anchor().Tick),
                    _=>throw new ChartEditException("ACTION","无法识别此编辑命令。")
                };
                c.Execute(displayed,request);
            });
            return true;
        }catch(ChartEditException ex)when(!ex.Message.Any(ch=>ch is >= '\u3400' and <= '\u9fff')){
            throw new ChartEditException(ex.Code,Message(ex.Code,ex.Message),ex);
        }
    }
}
