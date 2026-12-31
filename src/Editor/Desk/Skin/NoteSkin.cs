using Avalonia;
using Avalonia.Media;
using M11;

namespace AStudio;

// Skinning never confers editability. A missing reference remains a locked
// record even if its type has a familiar texture.
internal static class NoteSkin
{
    static IBrush Ink(string hex)=>new SolidColorBrush(Color.Parse(hex));
    internal static readonly IBrush TapColor=Ink("#FF797F"),AirColor=Ink("#46EE75"),
        Badge=Ink("#DC101927"),Shade=Ink("#200C1521"),DamageColor=Ink("#A5AEFF");
    static readonly IBrush TickUp=Ink("#083D20"),TickDown=Ink("#5C164E"),LockInk=Ink("#E7F1FD");
    static readonly Pen Up=new(TickUp,1.45),Down=new(TickDown,1.45),White=new(LockInk,1);

    internal static bool IsAir(Variant? variant,string kind)=>variant is {} v?v==Variant.AirUC:
        kind is "Kind7" or "Kind9" or "Kind10"||kind.StartsWith('a')||kind.StartsWith('S')||kind.StartsWith('C');

    internal static string? AirDirection(Variant? variant,string kind)=>variant==Variant.AirUC?"UC":kind switch{
        "aU" or "aUC"=>"UC","aUL"=>"UL","aUR"=>"UR",
        "aD" or "aDC"=>"DC","aDL"=>"DL","aDR"=>"DR",_=>null
    };

    internal static string? Family(Variant? variant,string kind,Node? projected=null){
        if(variant is {} v)return v switch{
            Variant.Tap=>"tap",Variant.AirUC=>"airup",Variant.Damage=>"dmg",
            Variant.Flick or Variant.FlickAuto or Variant.FlickLeft or Variant.FlickRight=>"flick",
            Variant.ExUp or Variant.ExDown or Variant.ExCentre or Variant.ExLeft or Variant.ExRight or
                Variant.ExRotateLeft or Variant.ExRotateRight or Variant.ExInOut=>"extap",
            _=>null
        };
        if(projected is {} n){
            if(n.Role=="CC")return null;
            if(Chain(n.Kind,n.Role) is {} face)return face;
        }
        return kind switch{
            "TAP" or "tN"=>"tap",
            "ExTAP" or "eU" or "eD" or "eC" or "eL" or "eR" or "eRL" or "eRR" or "eIO" or "eOI"=>"extap",
            "FLICK" or "fA" or "fL" or "fR" or "fN"=>"flick",
            "DAMAGE" or "dN"=>"dmg",
            "aU" or "aUC" or "aUL" or "aUR"=>"airup",
            "aD" or "aDC" or "aDL" or "aDR"=>"airdw",
            _=>null
        };
    }

    // Both projections use physical roles. Distinct tails are not inferred
    // from the last time on screen. CC controls have no note texture.
    internal static string? Chain(Kind kind,string role){
        bool tail=role is "EN" or "EX",head=role=="BG",interior=role is "ST" or "LC";
        if(kind==Kind.Hold)return tail?"holdend":head||interior?"hold":null;
        if(kind==Kind.Slide)return tail?"slideend":head||interior?"slide":null;
        if(kind==Kind.AirSlide)return tail?"ahtapend":head?"ahtap":interior?"ahact":null;
        return null;
    }

    // No bitmap atlas. Keep the bevel and markers readable at any lane width.
    static readonly IBrush Gleam=Ink("#60FFFFFF"),Sill=Ink("#53071430"),Stripe=Ink("#DEFFFFFF");
    static readonly Pen Rim=new(Ink("#DEFCFFFF"),1.1);
    static readonly IBrush TapFace=Ink("#F04860"),GoldFace=Ink("#FFCB26"),HoldFace=Ink("#FF9027"),
        SlideFace=Ink("#3682F0"),FlickFace=Ink("#19BACF"),UpFace=Ink("#19CF65"),DownFace=Ink("#F044A1");
    internal static bool Draw(DrawingContext dc,Variant kind,int width,Rect target)=>
        Paint(dc,Family(kind,""),width,target);
    internal static bool Paint(DrawingContext dc,string? family,int width,Rect target){
        if(family==null||width is <1 or >16||target.Width<=0||target.Height<=0||
           !double.IsFinite(target.X+target.Y+target.Width+target.Height))return false;
        var color=family switch{
            "tap"=>TapFace,"extap"=>GoldFace,"hold" or "holdend"=>HoldFace,
            "slide" or "slideend"=>SlideFace,"flick"=>FlickFace,"dmg"=>DamageColor,
            "ahtap" or "ahtapend" or "airup"=>UpFace,"ahact" or "airdw"=>DownFace,_=>null
        };
        if(color==null)return false;
        var w=target.Width;var h=target.Height;
        double r=Math.Min(w*.22,h*.36);
        dc.DrawRectangle(color,Rim,target,r,r);
        if(h<3||w<4)return true;
        double inset=Math.Min(2,w*.1);
        dc.DrawRectangle(Gleam,null,new Rect(target.X+inset,target.Y+h*.09,w-2*inset,h*.32),r*.5,r*.5);
        dc.DrawRectangle(Sill,null,new Rect(target.X+inset,target.Y+h*.72,w-2*inset,h*.19),r*.32,r*.32);
        double cx=target.Center.X,cy=target.Center.Y;
        if(family is "airup" or "airdw" or "flick"){
            var pen=family=="airdw"?Down:Up;
            double dx=Math.Min(6,Math.Min(w*.25,h*.35));
            double dy=dx*(family=="airdw"?-.55:.55);
            int count=family=="flick"?2:1;
            for(int i=0;i<count;i++){
                double x=cx+(i-.5*(count-1))*dx*1.3;
                if(family=="flick"){
                    dc.DrawLine(pen,new Point(x-dx*.4,cy-dx),new Point(x+dx*.4,cy));
                    dc.DrawLine(pen,new Point(x-dx*.4,cy+dx),new Point(x+dx*.4,cy));
                }else{
                    dc.DrawLine(pen,new Point(x-dx,cy+dy),new Point(x,cy-dy));
                    dc.DrawLine(pen,new Point(x+dx,cy+dy),new Point(x,cy-dy));
                }
            }
        }else if(!family.EndsWith("end",StringComparison.Ordinal)){
            double length=w*(family=="extap"?.77:.56);
            dc.DrawRectangle(Stripe,null,new Rect(cx-length*.5,cy-h*.072,length,h*.144),1,1);
        }
        return true;
    }
    internal static void Lock(DrawingContext dc,Rect tile){
        if(tile.Width<7||tile.Height<4)return;
        double h=Math.Min(tile.Height,11),w=Math.Min(h+1,tile.Width);
        double x=tile.Left+Math.Min(2,(tile.Width-w)*.5),y=tile.Center.Y-h*.5;
        dc.DrawRectangle(Badge,null,new Rect(x,y,w,h),1.5,1.5);
        var c=new Point(x+w*.5,y+h*.38);
        dc.DrawEllipse(null,White,c,h*.17,h*.18);
        dc.DrawRectangle(LockInk,null,new Rect(c.X-h*.29,y+h*.42,h*.58,h*.4),.55,.55);
    }

    // A single synchronous DrawField consumes this scratch map before
    // returning. Keep its capacity, never its previous masks or chart objects.
    [ThreadStatic] static Dictionary<long,(int Sky,int Ground)>? scratch;

    // Index only visible AIR ticks. Physical rows and pending changes use
    // the same two-lane-mask test, so selection order cannot hide a layer.
    internal static Dictionary<long,(int Sky,int Ground)>? Layers(ReadOnlySpan<Item> rows,ImmutableArray<Change> preview,Shape? hover=null){
        scratch?.Clear();
        Dictionary<long,(int Sky,int Ground)>? map=null;
        void Sky(long t,int x,int w){
            map??=scratch??=[];
            map[t]=(map.GetValueOrDefault(t).Sky|LaneClaims.Mask(x,w),0);
        }
        foreach(var n in rows)if(IsAir(n.Reference?.Short.Kind,n.Kind))Sky(n.Tick,n.X,n.Width);
        foreach(var change in preview)if(change.After is {Kind:Variant.AirUC} a)Sky(a.Tick,a.X,a.Width);
        if(hover is {Kind:Variant.AirUC} sky)Sky(sky.Tick,sky.X,sky.Width);
        if(map==null)return null;
        void Ground(long t,int x,int w){
            if(map.TryGetValue(t,out var mask))map[t]=(mask.Sky,mask.Ground|LaneClaims.Mask(x,w));
        }
        foreach(var n in rows)if(!IsAir(n.Reference?.Short.Kind,n.Kind))Ground(n.Tick,n.X,n.Width);
        foreach(var change in preview)if(change.After is {} a&&a.Kind!=Variant.AirUC)Ground(a.Tick,a.X,a.Width);
        if(hover is {} key&&key.Kind!=Variant.AirUC)Ground(key.Tick,key.X,key.Width);
        return map;
    }
}
