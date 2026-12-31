using System.Globalization;

namespace AStudio;

internal sealed partial class DesktopWindow {
    // A property edit must never change the brush preset, even when the
    // new value coincides with it. The mounted inspector owns the edit.
    CoordEdit110? WidthOwner81=>ViewingRoad&&roadEditing&&coords110 is {Input:null} item&&
        (writingCoord110||CoordBoundR5(item))?item:null;
    static bool TailWidth81(CoordEdit110 item)=>item.B!=null&&item.Pin>item.Start;
    int ShownWidth81=>widthDraft81?.Width??(WidthOwner81 is {} item?
        (TailWidth81(item)?item.B!.Value.Width:item.A.Width):session.Width);

    // +/- only offers widths that preserve the selected centre. The brush
    // has no fixed centre until placement and can use any integral width.
    int StepWidth813(int sign){
        int width=ShownWidth81;
        var e=WidthOwner81;
        if(e==null)return Math.Clamp(width+sign,1,16);
        bool both=e.B!=null&&(e.Pin<0||e.Path?.Pen is "hold" or "airhold");
        PenNode n=TailWidth81(e)&&!both?e.B!.Value:e.A;
        for(int candidate=width+sign;candidate is >=1 and <=16;candidate+=sign){
            if(!MargreteGrid.TrySpan(n.AxisX-candidate*.5,candidate,out _))continue;
            if(!both||MargreteGrid.TrySpan(e.B!.Value.AxisX-candidate*.5,candidate,out _))
                return candidate;
        }
        return width;
    }
    void SyncWidth81(){
        if(!ViewingRoad||closed||!buttons.TryGetValue("pen-minus",out var minus)||
            !buttons.TryGetValue("pen-plus",out var plus))return;
        var edit=WidthOwner81;
        int width=ShownWidth81;
        bool visible=edit!=null?width>0:roadTool!="line"&&sliceEdit?.Shape.Pen!="line"&&
            !(roadTool=="select"&&road.Marked.Count==1&&book.Current.Any(v=>v.Pen=="line"&&road.Marked.Contains(v.Id)));
        widthInput.IsVisible=minus.IsVisible=plus.IsVisible=visible;
        if(widthLabelR2!=null)widthLabelR2.IsVisible=visible;
        bool enabled=visible&&!Rolling&&(edit==null||!edit.Locked&&!HiddenNoteR5&&values110[2]!=null);
        minus.IsEnabled=enabled&&StepWidth813(-1)!=width;
        plus.IsEnabled=enabled&&StepWidth813(1)!=width;
        widthInput.IsEnabled=enabled;
        SyncNumbers();
    }

    bool ApplySelectedWidth81(int width){
        if(!ViewingRoad)return false;
        if(!widthInput.IsVisible||!widthInput.IsEnabled)throw new InvalidOperationException("当前音符不能调整键宽。");
        if(WidthOwner81==null)return false;
        FlushCoord110();
        if(WidthOwner81 is not {Locked:false} item||!CoordLive110(item)||invalidCoord110||values110[2]==null)
            throw new InvalidOperationException("请先检查当前音符的参数。");
        bool both=item.B!=null&&(item.Pin<0||item.Path?.Pen is "hold" or "airhold");
        int index=TailWidth81(item)&&!both?6:2;
        var field=values110[index];
        var other=both?values110[6]:null;
        string? old=field.Text,oldOther=other?.Text;
        string value=width.ToString(CultureInfo.InvariantCulture);
        void Set(string? a,string? b){
            setting110=true;
            try{field.Text=a;if(other!=null)other.Text=b;}
            finally{setting110=false;}
        }
        Set(value,value);
        UpdateCoord110(false);
        FlushCoord110();
        if(invalidCoord110){
            string? error=coordInfo110.Text;
            if(coords110==item){Set(old,oldOther);UpdateCoord110(false);}
            throw new InvalidOperationException(error??"无法修改键宽。");
        }
        SyncWidth81();
        return true;
    }
}
