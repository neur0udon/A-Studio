using Avalonia;
using Avalonia.Media;
using System.Globalization;

namespace AStudio;

// A wheel belongs to the canvas. Its hit areas, centre and ink use the same
// logical units, even when the window is small or the display scale changes.
internal static partial class WheelPaint
{
    static IBrush ColorOf(string hex)=>new SolidColorBrush(Color.Parse("#"+hex));
    static readonly IBrush Navy=ColorOf("0C1722"),Light=ColorOf("E6F4FD"),Dim=ColorOf("AFC2D3"),
        Panel=ColorOf("F21C3042"),Back=ColorOf("F10D1924"),Shadow=ColorOf("5A000711"),
        Current=ColorOf("254858"),Mint=ColorOf("70EFDA"),Honey=ColorOf("FFCE73"),
        Red=ColorOf("FF938A"),Blue=ColorOf("9AC9F9"),Green=ColorOf("77D8B7");
    static readonly Pen Hair=new(ColorOf("486177"),.8),Track=new(ColorOf("355166"),.85);
    static readonly string[] Titles=["选择","ExTAP U","FLICK A","DAMAGE","放置","改宽","框选","网格"];
    static readonly string[] Short=["选择","EX","FL","DMG","放置","改宽","框选","网格"];
    static readonly Typeface Face=new(EditorFonts.Family,FontStyle.Normal,FontWeight.SemiBold);
    static readonly CultureInfo Culture=CultureInfo.GetCultureInfo("zh-CN");
    [ThreadStatic]static Dictionary<(string,double,IBrush),FormattedText>? textCache;
    static void Caption(DrawingContext dc,Point at,string text,double size,IBrush ink){
        var cache=textCache??=[];
        var key=(text,size,ink);
        if(!cache.TryGetValue(key,out var line)){
            if(cache.Count>192)cache.Clear();
            line=new(text,Culture,FlowDirection.LeftToRight,Face,size,ink);
            cache[key]=line;
        }
        dc.DrawText(line,new Point(at.X-line.Width*.5,at.Y-line.Height*.5));
    }
    static Point Polar(double r,double t)=>new(r*Math.Sin(t),-r*Math.Cos(t));
    static StreamGeometry Sector(double angle,double inner,double outer,double half){
        var geometry=new StreamGeometry();
        using var path=geometry.Open();
        path.BeginFigure(Polar(inner,angle-half),true);
        const int n=20;
        for(int i=0;i<=n;i++)path.LineTo(Polar(outer,angle-half+2*half*i/n));
        for(int i=n;i>=0;i--)path.LineTo(Polar(inner,angle-half+2*half*i/n));
        path.EndFigure(true);
        return geometry;
    }
    sealed class WheelRings(double radius){
        internal readonly double Radius=radius;
        internal readonly StreamGeometry[] Face=Enumerable.Range(0,8)
            .Select(i=>Sector(i*Math.PI/4,radius*.31,radius-2,Math.PI/8-.014)).ToArray();
        internal readonly StreamGeometry[] Arc=Enumerable.Range(0,8)
            .Select(i=>Sector(i*Math.PI/4,radius-6,radius-3,Math.PI/8-.055)).ToArray();
    }
    [ThreadStatic]static WheelRings? geometry;
    static IBrush Shade(int i)=>i switch {1=>Honey,2=>Mint,3=>Red,7=>Green,_=>Blue};
    static void Icon(DrawingContext dc,int slot,Point c,IBrush ink,bool grid){
        var pen=new Pen(ink,1.65);
        Point P(double x,double y)=>new(c.X+x,c.Y+y);
        void L(double u,double v,double x,double y)=>dc.DrawLine(pen,P(u,v),P(x,y));
        switch(slot){
            case 0:
                L(-6,-7,-3,6);L(-6,-7,6,-1);L(-3,6,0,1);L(0,1,6,-1);L(0,1,5,7);break;
            case 1:case 2:case 3:
                dc.DrawRectangle(null,pen,new Rect(c.X-11,c.Y-4.5,22,9),2.5,2.5);
                if(slot==1){L(-3,1.5,0,-1.5);L(0,-1.5,3,1.5);}
                else if(slot==2){L(-6,0,-2,0);L(-2,0,0,-2);L(0,-2,2,0);L(2,0,6,0);}
                else {L(-2,-2,2,2);L(-2,2,2,-2);}break;
            case 4:
                L(-7,0,7,0);L(0,-7,0,7);break;
            case 5:
                L(-11,-5,-11,5);L(11,-5,11,5);L(-8,0,8,0);
                foreach(int d in new[]{-1,1}){L(d*5,-3,d*8,0);L(d*5,3,d*8,0);}break;
            case 6:
                foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1}){
                    L(x*8,y*6,x*8,y*1.7);L(x*8,y*6,x*3.7,y*6);
                }
                break;
            case 7:
                L(-7,-3,7,-3);L(-7,3,7,3);L(-3,-7,-3,7);L(3,-7,3,7);
                if(!grid)L(-9,8,9,-8);break;
        }
    }
    // The preserved flat view keeps its original slots. The stage binds art
    // to the same tool ids that the pointer returns, including EX and grid.
    static int StageArt(int i)=>DesktopWindow.StageId(i) switch{
        "grid"=>7,"fl"=>5,"sky"=>2,"slide"=>3,"hold"=>1,"tap"=>4,"select"=>0,"ex-toggle"=>6,
        _=>throw new InvalidOperationException("未知轮盘分区")
    };
    static readonly string[] stageNames=["不创建","Hold","Air","Slide","Tap","Flick","EX","网格"];
    static readonly string[] skyNames=["Up","Slide","Hold","Action","Crush","Down"];
    static readonly IBrush[] tints=[Blue,Honey,Green,ColorOf("65DEFF"),Red,Mint,Honey,Green];
    static readonly IBrush[] skyColors=[ColorOf("71F298"),ColorOf("BEBCFF"),ColorOf("9BE8B2"),ColorOf("DEA8FF"),ColorOf("F8ADCD"),ColorOf("FF96C8")];
    static void Badge(DrawingContext g,int slot,Point p,IBrush ink,bool grid,bool ex){
        var line=new Pen(ink,1.6);
        Point P(double x,double y)=>new(p.X+x,p.Y+y);
        void L(double u,double v,double x,double y)=>g.DrawLine(line,P(u,v),P(x,y));
        void Key(double x,double y)=>g.DrawRectangle(ink,null,new Rect(p.X+x-7,p.Y+y-2.25,14,4.5),1.6,1.6);
        switch(slot){
            case 1:case 3:
                double off=slot==3?5:0;
                L(-off-4,5,off-4,-5);L(-off+4,5,off+4,-5);Key(-off,5);Key(off,-5);break;
            case 2:
                L(-10,1,-5,-4);L(-5,-4,0,1);L(-10,6,-5,1);L(-5,1,0,6);
                L(6,-4,10,0);L(10,0,6,4);break;
            case 4:g.DrawRectangle(ink,null,new Rect(p.X-10,p.Y-4,20,8),2,2);break;
            case 5:Icon(g,2,p,ink,grid);break;
            case 6:
                g.DrawRectangle(null,line,new Rect(p.X-10,p.Y-5.5,20,11),5.5,5.5);
                g.DrawEllipse(ink,null,P(ex?4.5:-4.5,0),3.1,3.1);break;
            default:Icon(g,slot,p,ink,grid);break;
        }
        if(ex&&slot is 1 or 3 or 4){
            Caption(g,new Point(p.X+19,p.Y-6),"Ex",9,ink);
        }
    }
    internal static void Draw(DrawingContext dc,Point center,double r,int hover,int current,bool grid,bool native=false,bool perspective=false,bool ex=false,string? curve=null,string? brushLabel=null){
        using var local=dc.PushTransform(Matrix.CreateTranslation(center.X,center.Y));
        if(geometry==null||geometry.Radius!=r)geometry=new(r);
        var rings=geometry;
        dc.DrawEllipse(Shadow,null,new Point(0,2),r+4,r+4);
        dc.DrawEllipse(Back,Hair,default,r+1,r+1);
        bool compact=r<106;
        for(int i=0;i<8;i++){
            bool hot=hover==i,active=i==current;
            int art=perspective?StageArt(i):i;
            var tint=perspective?tints[art]:native&&i==4?Red:native&&i==5?Green:i==3?Blue:Shade(i);
            dc.DrawGeometry(hot?tint:active?Current:Panel,active&&!hot?new Pen(tint,1):Track,rings.Face[i]);
            if((active||art==7&&grid||perspective&&art==6&&ex)&&!hot)dc.DrawGeometry(tint,null,rings.Arc[i]);
            var pos=Polar(r*.662,i*Math.PI/4);
            string name=compact?Short[i]:i==7?(grid?"网格 开":"网格 关"):Titles[i];
            if(native&&i is 4 or 5)name=i==4?"TAP":"AIR";
            if(perspective)name=art==7?(grid?"网格 开":"网格 关"):stageNames[art];
            if(perspective&&art==6)name=ex?"EX 开":"EX 关";
            if(!compact){
                if(perspective)Badge(dc,art,new Point(pos.X,pos.Y-9),hot?Navy:tint,grid,ex);
                else if(native&&i==5)Caption(dc,new Point(pos.X,pos.Y-10),"↑",16,hot?Navy:tint);
                else if(native&&i==4)dc.DrawRectangle(hot?Navy:tint,null,new Rect(pos.X-10,pos.Y-13,20,7),2,2);
                else Icon(dc,i,new Point(pos.X,pos.Y-9),hot?Navy:tint,grid);
            }
            Caption(dc,new Point(pos.X,pos.Y+(compact?0:10)),name,compact?(r<86?9.5:10.5):i==3?11.5:12,hot?Navy:active?tint:Light);
            if(perspective&&i is 3 or 5&&!compact)Chevron(dc,Polar(r*.892,i*Math.PI/4),i*Math.PI/4,hot?Navy:tint);
        }
        var accent=hover>=0?perspective?tints[StageArt(hover)]:Shade(hover):Dim;
        dc.DrawEllipse(Navy,new Pen(hover<0?Current:accent,1.3),default,r*.285,r*.285);
        if(hover>=0)dc.DrawEllipse(accent,null,Polar(r*.29,hover*Math.PI/4),3,3);
        if(curve!=null){
            double size=compact?Math.Clamp(r*.111,7,10):11;
            Caption(dc,new Point(0,-size*.64),brushLabel??"松开",size,accent);
            Caption(dc,new Point(0,size*.77),curve,compact?size:12,Light);
        }else if(compact)Caption(dc,default,hover<0?"取消":perspective&&hover==2?"Air →":perspective&&hover==3?"Slide ↘":"松开",10.5,accent);
        else{
            Caption(dc,new Point(0,-7),hover<0?"工具":perspective&&hover==2?"Air →":perspective&&hover==3?"Slide ↘":perspective&&StageArt(hover)==6?(ex?"关闭 EX":"开启 EX"):(perspective?StageArt(hover):hover)==7?(grid?"隐藏":"显示"):"松开",13,accent);
            Caption(dc,new Point(0,9),"Esc 取消",10.5,Dim);
        }
    }
}
