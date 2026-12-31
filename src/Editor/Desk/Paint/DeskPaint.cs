using System.Globalization;
using Avalonia.Media;
using Pt=Avalonia.Point;
using Rect=Avalonia.Rect;

namespace AStudio;

// The desktop hands the renderer a DIP viewport. All note centres, outlines,
// grid lines and cursor positions share the hit tester's coordinate system.
internal static class DeskPaint
{
    static IBrush Ink(string hex)=>new SolidColorBrush(Color.Parse("#"+hex));
    static readonly IBrush
        Background=Ink("101924"),Strip=Ink("0D1620"),Field=Ink("13202D"),Quiet=Ink("142331"),
        InkDark=Ink("101E2B"),White=Ink("F0F7FC"),Muted=Ink("A1B5C7"),QuietText=Ink("829BB1"),
        Accent=Ink("68F4DA"),Ghost=Ink("274D51"),Hover=Ink("124DECD4"),
        Gold=Ink("F5BD5F"),Mint=Ink("62DACF"),Coral=Ink("FF8079"),
        Locked=Ink("263849"),LockText=Ink("B4C8D9"),LockEdge=Ink("7189A7"),
        Shade=Ink("66050E17"),Light=Ink("7DFFFFFF"),Deleted=Ink("5F303A"),
        Old=Ink("1A303D"),SourceText=Ink("88A4B7"),Alert=Ink("FF9E93");
    static readonly IPen
        Hair=new Pen(Ink("273948"),.7),Sub=new Pen(Ink("213244"),.65),
        Beat=new Pen(Ink("304556"),1),Bar=new Pen(Ink("536B7E"),1.1),
        Group=new Pen(Ink("40586B"),1),Centre=new Pen(Ink("56788B"),1.25),
        Edge=new Pen(LockEdge,.85),Rule=new Pen(Ink("2C4356"),1),
        Halo=new Pen(Accent,1.7),Outline=new Pen(White,1.45),
        CursorLine=new Pen(Ink("B068F4DA"),1),Guide=new Pen(Ink("7D68F4DA"),1.25),
        Invalid=new Pen(Coral,1.45),LockStroke=new Pen(LockText,1.1),DarkStroke=new Pen(InkDark,1.6);
    static readonly Typeface Ui=new(EditorFonts.Family,FontStyle.Normal,FontWeight.SemiBold);
    static readonly Typeface Digits=new(EditorFonts.Family,FontStyle.Normal,FontWeight.Bold);
    static readonly CultureInfo Locale=CultureInfo.GetCultureInfo("zh-CN");
    readonly record struct Label(string Value,double Size,IBrush Brush,bool Mono);
    [ThreadStatic] static Dictionary<Label,FormattedText>? glyphs;
    static void Text(DrawingContext dc,string value,double x,double y,double max,double size,IBrush brush,bool mono=false){
        if(max<size*.5||value.Length==0)return;
        var cache=glyphs??=[];
        var key=new Label(value,size,brush,mono);
        if(!cache.TryGetValue(key,out var text)){
            if(cache.Count>=768)cache.Clear();
            text=new FormattedText(value,Locale,FlowDirection.LeftToRight,mono?Digits:Ui,size,brush);
            cache.Add(key,text);
        }
        if(text.Width<=max)dc.DrawText(text,new Pt(x-text.Width*.5,y-text.Height*.5));
    }
    static void Box(DrawingContext dc,IBrush? fill,IPen? pen,double x,double y,double w,double h,double radius=0){
        if(w<=0||h<=0)return;
        double r=Math.Min(radius,.5*Math.Min(w,h));
        dc.DrawRectangle(fill,pen,new Rect(x,y,w,h),r,r);
    }
    static void Line(DrawingContext dc,IPen pen,double x,double y,double u,double v)=>
        dc.DrawLine(pen,new Pt(x,y),new Pt(u,v));

    // Text is still meaningful when colour is unavailable. ExTAP and FLICK
    // retain their exact short codes, especially IO vs OI and A vs existing N.
    static (string Large,string Small,IBrush Color) LabelFor(Variant v){
        var code=ShortCodes.Get(v);
        return code.Type switch {
            1=>("TAP","T",NoteSkin.TapColor),
            7=>("AIR "+code.Dir,code.Dir,NoteSkin.AirColor),
            2=>("EX "+code.Dir,code.Dir,Gold),
            3=>("FLICK "+code.Dir,code.Dir,Mint),
            _=>("DAMAGE","D",NoteSkin.DamageColor)
        };
    }
    internal static string ProtectedName(string kind)=>kind switch {
        "TAP" or "tN"=>"TAP","Kind5" or "hN"=>"HOLD","Kind6" or "sN"=>"SLIDE",
        "Kind7"=>"AIR","Kind9"=>"AIR SL","Kind10"=>"CRUSH",
        "aUC" or "aUL" or "aUR" or "aDC" or "aDL" or "aDR"=>"AIR "+kind[1..],
        "eOI"=>"OI",_ when kind.StartsWith('a')=>"AIR",_ when kind.StartsWith('C')=>"CRUSH",
        _ when kind.StartsWith('S')=>"AIR SL",_=>kind
    };
    static string ToolName(EditTool tool)=>tool switch {
        EditTool.Select=>"选择",EditTool.Place=>"放置",EditTool.Box=>"框选",
        EditTool.Width=>"改宽",EditTool.Erase=>"擦除",_=>"浏览"
    };
    static void DrawGrid(DrawingContext dc,Viewport p,ChartPoint? cursor,int divisions){
        double l=p.Left,r=p.Right,t=p.Top,b=p.Bottom;
        Box(dc,Strip,null,0,0,p.Width,t);
        Box(dc,Strip,null,0,b,p.Width,p.Height-b);
        for(int i=0;i<4;i++)Box(dc,i%2==0?Field:Quiet,null,p.X(i*4),t,4*p.LaneWidth,b-t);
        if(cursor is {} at){
            Box(dc,Hover,null,p.X(at.Lane),t,p.LaneWidth,b-t);
            Box(dc,Accent,null,p.X(at.Lane),t-2,p.LaneWidth,2);
        }
        int cadence=p.LaneWidth>=19?1:p.LaneWidth>=10?2:4;
        for(int i=0;i<=16;i++){
            var pen=i==8?Centre:i%4==0?Group:Hair;
            Line(dc,pen,p.X(i),t,p.X(i),b);
            if(i<16&&(i%cadence==0||cursor?.Lane==i)&&
               (cadence==1||cursor==null||Math.Abs(cursor.Value.Lane-i)>=cadence||cursor.Value.Lane==i))
                Text(dc,i.ToString("D2",CultureInfo.InvariantCulture),p.X(i+.5),14,
                    Math.Min(p.LaneWidth*cadence,26),11.5,cursor?.Lane==i?Accent:i%4==0?White:Muted,true);
        }
        Text(dc,"小节",l*.5,14,l-8,11.5,Muted);
        Text(dc,"TICK",r+(p.Width-r)*.5,14,p.Width-r-8,11.5,Muted,true);
        double cy=cursor is {} c?p.Y(c.Tick):double.NaN;
        double prevBar=b+36,prevTick=b+36;
        foreach(var g in p.Lines(divisions)){
            double y=p.Y(g.Tick);
            Line(dc,g.IsBar?Bar:g.IsBeat?Beat:Sub,l,y,r,y);
            if(!g.IsBeat)continue;
            Line(dc,g.IsBar?Bar:Beat,l-(g.IsBar?10:5),y,l,y);
            Line(dc,g.IsBar?Bar:Beat,r,y,r+(g.IsBar?10:5),y);
            if(g.IsBar&&prevBar-y>=23){
                string number=(g.Bar+1).ToString("D2",CultureInfo.InvariantCulture);
                if(number.Length<=4){
                    Text(dc,number,24,y,39,13,White,true);
                    Text(dc,$"{g.Top}/{g.Bottom}",58,y,37,10.5,Muted,true);
                }else Text(dc,number,40,y,73,11.5,White,true);
                prevBar=y;
            }
            if(prevTick-y>=18&&(double.IsNaN(cy)||Math.Abs(cy-y)>17)){
                Text(dc,g.Tick.ToString(CultureInfo.InvariantCulture),r+52,y,p.Width-r-17,
                    g.IsBar?11.5:10.5,g.IsBar?White:QuietText,true);
                prevTick=y;
            }
        }
        Line(dc,Group,l,t,r,t);Line(dc,Group,l,b,r,b);
        if(cursor is not {} point)return;
        Line(dc,CursorLine,l,cy,r+8,cy);
        Box(dc,Accent,null,r+8,cy-9,p.Width-r-16,18,4);
        Text(dc,point.Tick.ToString(CultureInfo.InvariantCulture),r+(p.Width-r)*.5,cy,p.Width-r-20,12,InkDark,true);
    }
    static void Lock(DrawingContext dc,double cx,double y){
        Box(dc,null,LockStroke,cx-2.35,y-4,4.7,5,2);
        Box(dc,LockText,null,cx-3.75,y-.8,7.5,5,1.1);
        Box(dc,Locked,null,cx-.55,y+.35,1.1,2.3);
    }
    static void Arrow(DrawingContext dc,double x,double y,Variant kind){
        if(kind is Variant.FlickLeft or Variant.ExLeft or Variant.FlickRight or Variant.ExRight){
            var dir=kind is Variant.FlickLeft or Variant.ExLeft?-1:1;
            Line(dc,DarkStroke,x-dir*3,y-3,x+dir,y);
            Line(dc,DarkStroke,x-dir*3,y+3,x+dir,y);
        }else if(kind is Variant.ExUp or Variant.ExDown or Variant.AirUC){
            var dir=kind==Variant.ExDown?1:-1;
            Line(dc,DarkStroke,x-3,y-dir*1.5,x,y+dir*2);
            Line(dc,DarkStroke,x+3,y-dir*1.5,x,y+dir*2);
        }else Box(dc,InkDark,null,x-1.5,y-1.5,3,3,1.5);
    }
    enum Pass { Note, Source, Target, Remove }
    static void DrawKey(DrawingContext dc,Viewport p,long tick,int lane,int width,Variant? variant,
        string kind,bool selected,Pass pass,bool dense,bool split,string? physical=null){
        if(tick<p.Origin||tick>p.Far||lane is <0 or >=16||width<1||width>16-lane)return;
        double left=p.X(lane),right=p.X(lane+width),y=p.Y(tick);
        double pad=Math.Min(1.9,(right-left)*.06);
        double x=left+pad,w=right-left-2*pad,cx=(left+right)/2;
        bool blocked=variant==null,ghost=pass==Pass.Source,remove=pass==Pass.Remove;
        bool focus=selected||pass==Pass.Target||remove;
        if(kind=="Kind7"&&physical=="airup")kind="aUC";
        bool air=NoteSkin.IsAir(variant,kind);
        string? family=physical??NoteSkin.Family(variant,kind);
        var tile=variant is {} k?LabelFor(k):(ProtectedName(kind),"",LockEdge);
        var fill=remove?Deleted:ghost?Old:blocked?Locked:tile.Item3;
        double h=dense&&!focus?5:14;
        if(split){
            h=dense&&!focus?3:9.25;
            y+=(air?-1:1)*(h*.5+.7);
        }
        var rect=new Rect(x,y-h*.5,w,h);
        double margin=split?.65:1.45;
        if(focus)Box(dc,null,remove?Invalid:pass==Pass.Target?Outline:Halo,x-1.6,rect.Top-margin,w+3.2,h+2*margin,2.5);
        if(h>7&&!split)Box(dc,Shade,null,x,rect.Top+2,w,h,3);
        Box(dc,fill,blocked||ghost?Edge:null,x,rect.Top,w,h,split?2:3);
        if(h<=5)return;
        if(remove){
            Line(dc,Invalid,x+2,y,right-pad-2,y);
        }else if(blocked){
            if(w>=10)Lock(dc,x+(split?6:8),y);
            // Reserve a small high-contrast label beside the lock. The other
            // end stays visible even when the two layers have identical X.
            double font=split?8.5:10.5;
            string full=family switch{
                "holdend"=>"HOLD END","slideend"=>"SLIDE END","ahtapend"=>"AIR END",
                "ahact"=>"AIR ACT",_=>tile.Item1
            };
            double start=x+(split?12:16);
            double available=rect.Right-start-3;
            string caption=full.Length*font*.61+5<=available?full:tile.Item1;
            if(caption.Length*font*.61+5>available)caption=family switch{
                "hold" or "holdend"=>"H","slide" or "slideend"=>"S","ahtap" or "ahtapend"=>"AS",
                "ahact"=>"AC","airup" or "airdw"=>NoteSkin.AirDirection(null,kind)??"A",
                "tap"=>"T","dmg"=>"D","flick"=>"F","extap"=>"EX",_=>air?"AIR":tile.Item1
            };
            double room=caption.Length*font*.61+5;
            if(room<=available){
                Text(dc,caption,start+room*.5,y,room-2,font,White,true);
            }
        }else{
            bool large=tile.Item1.Length*6.6+9<=w;
            bool icon=!ghost&&w>=tile.Item1.Length*6.6+31;
            if(icon)Arrow(dc,x+10,y,variant!.Value);
            Text(dc,large?tile.Item1:tile.Item2,cx+(icon?3:0),y,w-(icon?23:3),split?9.5:11,ghost?SourceText:InkDark,true);
        }
        if(focus&&!remove&&w>16){
            Box(dc,White,null,x-2.5,y-2.5,4.5,5,1);
            Box(dc,White,null,x+w-2,y-2.5,4.5,5,1);
        }
    }
    static void DrawField(DrawingContext dc,Viewport p,Frame frame,PhysicalSkin skin,ImmutableArray<int> selection,
        ImmutableArray<Change> pending,ChartPoint? cursor,EditTool tool,Variant kind,int width){
        var rows=p.Visible(frame);
        Shape? hover=null;
        if(tool==EditTool.Place&&pending.IsEmpty&&cursor is {} spot&&width is >=1 and <=16&&
           LaneClaims.Free(p.RecordsAt(frame,spot.Tick),spot.Lane,width,kind)&&Controller.HasTemplate(frame)&&
           (frame.NativeLayers||kind is not (Variant.Tap or Variant.AirUC))&&
           kind is not (Variant.Flick or Variant.FlickLeft or Variant.FlickRight))
            hover=new(kind,spot.Tick,spot.Lane,width);
        var layers=NoteSkin.Layers(rows,pending,hover);
        bool Split(long t,int x,int span)=>layers!=null&&layers.TryGetValue(t,out var mask)&&
            (mask.Sky&mask.Ground&LaneClaims.Mask(x,span))!=0;
        var selected=selection.IsEmpty?null:selection.ToHashSet();
        var moving=pending.IsEmpty?null:pending.Select(c=>c.Index).ToHashSet();
        bool dense=rows.Length>(p.Bottom-p.Top)/6;
        foreach(var n in rows){
            if(selected?.Contains(n.Index)==true)continue;
            DrawKey(dc,p,n.Tick,n.X,n.Width,n.Reference?.Short.Kind,n.Kind,false,Pass.Note,dense,Split(n.Tick,n.X,n.Width),skin[n.Index]);
        }
        foreach(var idx in selection){
            if((uint)idx>=(uint)frame.Items.Length)continue;
            var n=frame.Items[idx];
            bool movingKey=moving?.Contains(idx)==true;
            DrawKey(dc,p,n.Tick,n.X,n.Width,n.Reference?.Short.Kind,n.Kind,!movingKey,
                movingKey?Pass.Source:Pass.Note,false,Split(n.Tick,n.X,n.Width),skin[n.Index]);
        }
        if(pending.Length<=32)foreach(var c in pending){
            if(c.Before is not {} a||c.After is not {} z||a.Tick<p.Origin||a.Tick>p.Far||z.Tick<p.Origin||z.Tick>p.Far)continue;
            Line(dc,Guide,p.X(a.X+a.Width*.5),p.Y(a.Tick),p.X(z.X+z.Width*.5),p.Y(z.Tick));
        }
        foreach(var c in pending){
            var n=c.After??c.Before;
            if(n!=null)DrawKey(dc,p,n.Tick,n.X,n.Width,n.Kind,"",false,c.After==null?Pass.Remove:Pass.Target,false,Split(n.Tick,n.X,n.Width));
        }
        if(cursor is not {} target||tool!=EditTool.Place||!pending.IsEmpty||width is <1 or >16)return;
        double x=p.X(target.Lane),y=p.Y(target.Tick),w=p.X(Math.Min(16,target.Lane+width))-x;
        if(hover!=null){
            bool split=Split(target.Tick,target.Lane,width);
            using(dc.PushOpacity(.51))
                DrawKey(dc,p,target.Tick,target.Lane,width,kind,"",false,Pass.Note,false,split);
            double h=split?9.25:14;
            if(split)y+=(kind==Variant.AirUC?-1:1)*(h*.5+.7);
            Box(dc,null,Outline,x+1,y-h*.5,w-2,h,2);
        }else{
            Box(dc,null,Invalid,x+1,y-7,w-2,14,3);
            Line(dc,Invalid,x+2,y+6,x+w-2,y-6);
        }
    }
    static void Legend(DrawingContext dc,double x,double y,string caption,IBrush color){
        Box(dc,color,null,x,y-4,13,8,1.5);
        Text(dc,caption,x+36,y,42,10.75,Muted,true);
    }
    static void Footer(DrawingContext dc,Viewport p,Frame frame,ChartPoint? cursor,int divisions,EditTool tool,
        Variant kind,int width,int selected,int blocked,int preview){
        double w=p.Width,y=p.Bottom+22;
        Box(dc,Ghost,null,12,y-9,48,18,4);
        Text(dc,ToolName(tool),36,y,46,11.5,Accent);
        var key=LabelFor(kind);
        string position=cursor is {} at?$"X {at.Lane:D2}":"X --";
        string grid=GridDensity.Display(divisions);
        if(w>=365)Text(dc,key.Large,97,y,65,11.5,key.Color,true);
        if(w>=430)Text(dc,$"宽 {width}",156,y,54,11.5,White);
        double gx=w>=430?230:w>=365?181:112;
        Text(dc,grid,gx,y,92,11.5,Muted);
        if(w>=520)Text(dc,position,313,y,62,12,Accent,true);
        if(w>=696&&cursor is {} beat){
            var rows=p.RecordsAt(frame,beat.Tick);
            if(!rows.IsEmpty){
                int mask=0;
                foreach(var n in rows)mask|=LaneClaims.Mask(n.X,n.Width);
                int lanes=System.Numerics.BitOperations.PopCount((uint)mask);
                Text(dc,$"同拍 {rows.Length} 个物件 · 占 {lanes} 轨",450,y,176,11.5,rows.Length>1?Mint:Muted);
            }
        }
        string status=preview>0?$"预览 {preview}":blocked>0?$"只读 {blocked} / 已选 {selected}":$"已选 {selected}";
        double room=w-(w>=520?360:gx+56)-12;
        if(room>=40)Text(dc,status,w-12-Math.Min(room,144)*.5,y,Math.Min(room,144),11.5,blocked>0?Alert:White);
        Line(dc,Rule,12,y+13,w-12,y+13);
        y+=26;
        if(w>=350){
            Legend(dc,14,y,"TAP",NoteSkin.TapColor);
            Legend(dc,70,y,"ExTAP",Gold);
            Legend(dc,132,y,"FLICK",Mint);
            Legend(dc,194,y,"DMG",NoteSkin.DamageColor);
            Legend(dc,250,y,"AIR",NoteSkin.AirColor);
            double end=310;
            Lock(dc,end,y);Text(dc,"只读",end+21,y,30,11,Muted);
        }else{
            Lock(dc,20,y);Text(dc,"只读",44,y,38,11,Muted);
        }
        if(w>=544||w is >=245 and <350)
            Text(dc,$"{Math.Ceiling(p.Origin):0}  –  {Math.Floor(p.Far):0}",w-96,y,163,11,Muted,true);
    }
    internal static void Draw(DrawingContext dc,Viewport pane,Frame frame,Controller edit,ChartPoint? cursor,
        int divisions,EditTool tool,Variant kind,int width,bool showGrid=true,ChartPoint? placement=null){
        Box(dc,Background,null,0,0,pane.Width,pane.Height);
        if(!pane.Matches(frame.Key)||divisions<0)return;
        if(cursor is {} at&&(at.Lane is <0 or >=16||at.Tick<pane.Origin||at.Tick>pane.Far))cursor=null;
        var selection=edit.Selection;
        var preview=edit.Preview;
        if(preview.IsEmpty && edit.Pattern is {} pattern && pattern.Key==frame.Key)preview=pattern.Rows;
        int blocked=selection.Count(i=>(uint)i<(uint)frame.Items.Length&&frame.Items[i].Reference==null);
        DrawGrid(dc,pane,cursor,showGrid?divisions:1);
        DrawField(dc,pane,frame,edit.SkinFaces(frame),selection,preview,placement,tool,kind,width);
        Footer(dc,pane,frame,cursor,divisions,tool,kind,width,selection.Length,blocked,preview.Length);
    }
}
