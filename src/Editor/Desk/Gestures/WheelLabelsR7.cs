using Avalonia;
using Avalonia.Media;

namespace AStudio;

internal static partial class WheelPaint {
    static void Chevron(DrawingContext dc,Point p,double angle,IBrush ink){
        var side=Polar(3,angle+Math.PI*.5);
        var tip=Polar(3,angle);
        var pen=new Pen(ink,1.55);
        var peak=new Point(p.X+tip.X,p.Y+tip.Y);
        dc.DrawLine(pen,new Point(p.X+side.X,p.Y+side.Y),peak);
        dc.DrawLine(pen,p-side,peak);
    }
    static readonly StreamGeometry[] curveIcons=Enumerable.Range(0,4).Select(i=>{
        var line=new StreamGeometry();
        using var path=line.Open();
        path.BeginFigure(default,false);
        for(int k=1;k<=14;k++){
            double t=k/14d;
            path.LineTo(new Point(13*t,-10*PenCurve.Weight(i,t)));
        }
        path.EndFigure(false);
        return line;
    }).ToArray();
    static readonly string[] directions=["偏左","中","偏右"];
    static void DirectionIcon(DrawingContext g,Point center,bool down,int index,IBrush ink){
        double phi=(down?Math.PI:0)+(down?1-index:index-1)*.65;
        var delta=Polar(5,phi);
        var tail=center-delta;
        g.DrawLine(new Pen(ink,1.6),tail,new Point(center.X+delta.X,center.Y+delta.Y));
        var step=Polar(2,phi);
        Chevron(g,new Point(center.X+step.X,center.Y+step.Y),phi,ink);
    }
    sealed class PageRings(WheelPageR7 page,double r){
        internal readonly double Radius=r;
        internal readonly StreamGeometry? Fan=page is WheelPageR7.Up or WheelPageR7.Down?
            Sector(FanAxis(page),r*.275,r+1,Math.PI/3):null;
        internal readonly StreamGeometry[] Slices=Make(page,r,false),Marks=Make(page,r,true);
        static StreamGeometry[] Make(WheelPageR7 p,double radius,bool marks){
            int n=Spokes(p);
            return Enumerable.Range(0,Items(p).Length).Select(i=>Sector(RingGeometry.Angle(i,n,Rotation(p)),
                marks?radius-6:radius*RingGeometry.CancelRatio,marks?radius-3:radius-2,Math.PI/n-(marks?.054:.014))).ToArray();
        }
    }
    static void HoldChoices(DrawingContext dc,double r,int hover,bool tail){
        bool selecting=hover==HoldToolR7;
        dc.DrawEllipse(Shadow,null,new Point(0,2),r+4,r+4);
        dc.DrawEllipse(selecting?Current:Panel,selecting?new Pen(Mint,1.5):Hair,default,r+1,r+1);
        double size=Math.Min(13,r*.11);
        var ink=selecting?Mint:Light;
        for(int sign=-1;sign<=1;sign+=2){
            double x=sign*r*.66;
            // Plain Air Hold has a generous target on either side of the hub.
            dc.DrawLine(new Pen(ink,2),new Point(x,-size*1.65),new Point(x,-size*.35));
            dc.DrawEllipse(ink,null,new Point(x,-size*.35),size*.21,size*.21);
            dc.DrawRectangle(ink,null,new Rect(x-size*.6,-size*1.8,size*1.2,size*.33),1,1);
            Caption(dc,new Point(x,size*.9),"Hold",size,ink);
        }
        void Button(bool endpoint){
            var rect=HoldOption(r,endpoint);
            var at=rect.Center;
            bool hot=hover==(endpoint?NodeEndR7:HoldCancelR7);
            var edge=endpoint&&tail?Mint:Dim;
            var text=hot?Navy:endpoint&&tail?Mint:Light;
            dc.DrawRectangle(hot?Mint:Navy,new Pen(hot?Mint:edge,1),rect,5,5);
            if(endpoint){
                var mark=new Rect(at.X-size*3.35,at.Y-size*.39,size*.78,size*.78);
                dc.DrawRectangle(tail?text:null,new Pen(text,1.1),mark,1.4,1.4);
                Caption(dc,new Point(at.X+size*.62,at.Y),"终点Action",size,text);
            }else Caption(dc,at,"取消",size,text);
        }
        Button(true);Button(false);
    }
    [ThreadStatic]static Dictionary<WheelPageR7,PageRings>? ringsByPage;
    static void DwellArc(DrawingContext dc,double radius,double angle,int count,double delay,IBrush ink){
        if(delay<=0)return;
        double start=angle-Math.PI/count+.052;
        double length=(Math.PI*2/count-.104)*delay;
        var pen=new Pen(ink,2.5,lineCap:PenLineCap.Round);
        Point a=Polar(radius-5,start);
        int segments=Math.Max(2,(int)(length*24));
        for(int j=1;j<=segments;j++){
            Point b=Polar(radius-5,start+length*j/segments);
            dc.DrawLine(pen,a,b);a=b;
        }
    }
    static string PageTitle(WheelPageR7 page)=>page switch{
        WheelPageR7.Air=>"Air",WheelPageR7.Line=>"Air Slide",WheelPageR7.Ground=>"Slide",
        WheelPageR7.Crush=>"Crush",WheelPageR7.Hold=>"Air Hold",WheelPageR7.Up=>"Up",
        WheelPageR7.Down=>"Down",WheelPageR7.More=>"X / Z",_=>"Tap"
    };
    internal static void LabelsR7(DrawingContext dc,WheelPageR7 page,Point center,double r,
        int hover,int current,bool grid,bool ex,int air,int ground,int crush,bool plane,
        bool head,bool tail,double progress,BrushState81 memory){
        bool compact=r<106;
        if(page==WheelPageR7.Main){
            string? remembered=hover switch{
                2=>memory.Sky switch{
                    0 or 5=>directions[1],
                    1=>PenCurve.Label813(air),
                    4=>PenCurve.Label813(crush),
                    _=>skyNames[memory.Sky]
                },
                3=>PenCurve.Label813(ground),
                5=>memory.Damage?"Damage":"Tap",
                _=>null
            };
            string? label=hover switch{
                2=>memory.Sky is 2 or 3?"Air":skyNames[memory.Sky],
                3=>"Slide",
                5=>"松开",
                _=>null
            };
            Draw(dc,center,r,hover,current,grid,perspective:true,ex:ex,curve:remembered,brushLabel:label);
            using var offset=dc.PushTransform(Matrix.CreateTranslation(center.X,center.Y));
            if(NextR7(page,hover)!=null)DwellArc(dc,r,hover*Math.PI/4,8,progress,Navy);
            return;
        }
        var cache=ringsByPage??=[];
        if(!cache.TryGetValue(page,out var rings)||rings.Radius!=r)rings=cache[page]=new(page,r);
        var ids=Items(page);
        int count=ids.Length;
        using var local=dc.PushTransform(Matrix.CreateTranslation(center.X,center.Y));
        if(rings.Fan is {} fan){
            dc.DrawGeometry(Back,Hair,fan);
            dc.DrawEllipse(Back,Hair,default,r*RingGeometry.CancelRatio,r*RingGeometry.CancelRatio);
        }else if(page==WheelPageR7.Hold)HoldChoices(dc,r,hover,tail);
        else{
            dc.DrawEllipse(Shadow,null,new Point(0,2),r+4,r+4);
            dc.DrawEllipse(Back,Hair,default,r+1,r+1);
        }
        IBrush accent=Dim;
        if(page==WheelPageR7.Hold&&hover>=0)accent=Mint;
        bool tools=page==WheelPageR7.Air;
        bool directionsPage=page is WheelPageR7.Up or WheelPageR7.Down;
        bool basic=page is WheelPageR7.Crush or WheelPageR7.Line or WheelPageR7.Ground;
        // RPE codes overlap action IDs such as More. No RPE curve owns a spoke.
        if((basic||page==WheelPageR7.More)&&current>=8)current=-1;
        int spokes=Spokes(page);
        for(int i=0;i<count&&page!=WheelPageR7.Hold;i++){
            int k=ids[i];
            bool neutral=k<0,hot=!neutral&&hover==k;
            bool endpoint=k is NodeStartR7 or NodeEndR7;
            bool next=NextR7(page,k)!=null;
            var tint=neutral?Dim:tools?skyColors[k]:endpoint?Mint:k==DamageR8?Red:k==NormalTap81?tints[4]:
                page==WheelPageR7.Ground?tints[3]:page==WheelPageR7.Crush?skyColors[4]:
                directionsPage?skyColors[page==WheelPageR7.Up?0:5]:skyColors[1];
            bool on=!neutral&&(endpoint?(k==NodeStartR7?head:tail):k==ModeR7?plane:
                k==current||basic&&k==MoreR7&&current>=4);
            var ink=hot?Navy:neutral?Dim:on?tint:Light;
            double angle=RingGeometry.Angle(i,spokes,Rotation(page));
            dc.DrawGeometry(hot?tint:neutral?Back:on?Current:Panel,on&&!hot?new Pen(tint,1):Track,rings.Slices[i]);
            if(on&&!hot)dc.DrawGeometry(tint,null,rings.Marks[i]);
            if(hot){
                accent=tint;
                if(next)DwellArc(dc,r,angle,count,progress,Navy);
            }
            var pos=RingGeometry.At(default,r,i,spokes,Rotation(page));
            double font=compact?(r<86?9.5:10.8):12.5;
            string text=neutral?"取消":endpoint?k==NodeStartR7?"头节点":"尾节点":
                tools?skyNames[k]:directionsPage?directions[k]:k==DamageR8?"Damage":k==NormalTap81?"Tap":
                k==ModeR7?"高度":k==MoreR7?"更多":PenCurve.Label813(k);
            string? sub=endpoint?null:k==ModeR7?(plane?"X/Z":"Z8"):
                tools&&k==1?PenCurve.Label813(air):tools&&k==4?PenCurve.Label813(crush):
                k==MoreR7?"X / Z":null;
            if(sub!=null){
                double dy=compact?6.5:8.5;
                Caption(dc,new Point(pos.X,pos.Y-dy),text,font,ink);
                Caption(dc,new Point(pos.X,pos.Y+dy),sub,font-1,hot?Navy:tint);
            }else if(directionsPage){
                double gap=compact?7:10;
                DirectionIcon(dc,new Point(pos.X,pos.Y-gap),page==WheelPageR7.Down,k,hot?Navy:tint);
                Caption(dc,new Point(pos.X,pos.Y+gap),text,font,ink);
            }else if(!compact&&basic&&k is >=0 and <4){
                using(dc.PushTransform(Matrix.CreateTranslation(pos.X-6.5,pos.Y-4)))
                    dc.DrawGeometry(null,new Pen(hot?Navy:tint,1.8),curveIcons[k]);
                Caption(dc,new Point(pos.X,pos.Y+9),text,14,ink);
            }else Caption(dc,pos,text,font,ink);
            if(next&&!compact)Chevron(dc,Polar(r*.893,angle),angle,hot?Navy:tint);
        }
        dc.DrawEllipse(Navy,new Pen(hover<0?Current:accent,1.3),default,r*.285,r*.285);
        if(compact)Caption(dc,default,PageTitle(page),Math.Min(10,r*.12),accent);
        else{
            Caption(dc,new Point(0,-7),PageTitle(page),12,accent);
            string hint=hover==MoreR7?"停留展开":hover>=0?"松开选用":"Esc 取消";
            Caption(dc,new Point(0,9),hint,10.5,Dim);
        }
    }
}
