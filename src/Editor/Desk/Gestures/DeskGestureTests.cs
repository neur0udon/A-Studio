namespace AStudio;

// Model-level checks, independent of Avalonia visual/input initialisation.
// They intentionally make no claim about physical OS pointer delivery.
internal static class DeskGestureTests
{
    internal static int Run(Func<string,Document> open){
        int count=0;
        void Check(bool ok,string topic){
            if(!ok)throw new InvalidDataException("Desk gestures · "+topic);
            count++;
        }
        Check(!DeskMotion.Fits(208.9,720)&&!DeskMotion.Fits(1000,96.9)&&
            !DeskMotion.Fits(double.NaN,720)&&DeskMotion.Fits(209,97),"viewport margins");
        Check(DeskMotion.Origin(1,3840)==0&&DeskMotion.Origin(DeskMotion.Limit,3840)==DeskMotion.Limit-3840,
            "navigation clamps");
        foreach(string layout in new[]{"B","T","G"}){
            var d=open(layout);
            var r=new InputRouter(d);
            var seed=d.View;
            RevisionKey Key()=>d.View.Key;
            int index=seed.Items.Length;
            Shape Current()=>d.View.Items[index].Reference!.Short;
            long tick=layout=="B"?16320:14400;
            double origin=layout=="B"?15360:13440;
            foreach(var (w,h) in new[]{(980d,660d),(731.2,552.8),(1549.5,932.5)}){
                var v=new Viewport(d,w,h,1,origin,3840);
                var p=v.Project(new(tick,2));
                Check(v.Point(p,4)==new ChartPoint(tick,2),"quarter-height projection");
                var jumped=new Viewport(d,w,h,1,DeskMotion.Origin(tick,v.Range),v.Range);
                Check(Math.Abs(jumped.Tick(DeskMotion.ZoomY(jumped,null))-tick)<1e-7,"jump places tick a third up");
                Check(DeskMotion.ZoomY(v,new(tick,2))==p.Y&&
                    DeskMotion.ZoomY(v,new(0,2))==DeskMotion.ZoomY(v,null),"toolbar zoom anchor");
                var moved=DeskMotion.Wheel(v,1,p.Y,false);
                Check(moved.Origin==origin+320&&moved.Range==v.Range,"wheel step");
                Check(DeskMotion.Wheel(moved,-1,p.Y,false).Origin==origin,"opposite wheel");
                var zoom=DeskMotion.Wheel(v,1,p.Y,true);
                Check(zoom.Range<v.Range&&Math.Abs(zoom.Tick(p.Y)-tick)<1e-7,"zoom around cursor");
                var restored=DeskMotion.Wheel(zoom,-1,p.Y,true);
                Check(Math.Abs(restored.Range-v.Range)<1e-7&&Math.Abs(restored.Origin-origin)<1e-7,
                    "inverse zoom");
                Check(DeskMotion.Wheel(v,1,-99,true).Far==v.Far&&
                    DeskMotion.Wheel(v,1,v.Height+99,true).Origin==v.Origin,"margin wheel clamps");
            }
            var pane=new Viewport(d,960,600,1,origin,3840);
            var at=pane.Project(new(tick,2));
            r.Configure(Variant.FlickAuto,4,4);
            Check(r.Button(Key(),"tools.place"),"place mode");
            long initial=r.BeginPixel(Key(),pane,at);
            Check(initial>0&&d.View==seed&&r.Control.Preview.Single().After==new Shape(Variant.FlickAuto,tick,2,4),
                "no edit on press");
            var changed=DeskMotion.Wheel(pane,1,at.Y,true);
            Check(!r.EndPixel(initial,changed,at)&&!r.Captured&&r.Control.Preview.IsEmpty&&d.View==seed,
                "view change cancels capture");
            long lost=r.BeginPixel(Key(),pane,at);
            r.LoseCapture(lost);
            long valid=r.BeginPixel(Key(),pane,at);
            r.LoseCapture(lost);
            Check(!r.EndPixel(lost,pane,at)&&r.Captured&&Key()==seed.Key,"late capture loss");
            Check(r.EndPixel(valid,pane,at)&&Current()==new Shape(Variant.FlickAuto,tick,2,4)&&!r.Captured,
                "one A insertion");
            Check(r.Button(Key(),"selection.box"),"box mode");
            var a=pane.Project(new(tick-20,2));
            var b=pane.Project(new(tick+20,5));
            var box=r.BeginPixel(Key(),pane,b);
            Check(r.UpdatePixel(box,pane,a)&&r.EndPixel(box,pane,a)&&r.Control.Selection.SequenceEqual(new[]{index}),
                "reverse rectangle selects by lane and tick");
            r.Control.Turn(Variant.FlickLeft);
            Check(Current().Kind==Variant.FlickLeft&&d.View.UndoCount==2,"A then L, two commands");
            Check(r.Button(Key(),"tools.select"),"select mode");
            var pressAt=at with{Y=at.Y+5};
            var to=pressAt with{X=pressAt.X+pane.LaneWidth};
            long drag=r.BeginPixel(Key(),pane,pressAt);
            Check(r.UpdatePixel(drag,pane,to)&&r.Control.Preview.Single().After==new Shape(Variant.FlickLeft,tick,3,4),
                "off-centre horizontal drag");
            r.Context(EditMode.Unfocused);r.Context(EditMode.Canvas);
            Check(!r.EndPixel(drag,pane,to)&&Current().X==2&&d.View.UndoCount==2,"blur abandons drag");
            drag=r.BeginPixel(Key(),pane,pressAt);
            Check(r.EndPixel(drag,pane,to)&&Current()==new Shape(Variant.FlickLeft,tick,3,4)&&d.View.UndoCount==3,
                "one command on drag release");
            Check(r.Button(Key(),"history.undo")&&Current().X==2&&r.Button(Key(),"history.undo")&&
                Current().Kind==Variant.FlickAuto&&r.Button(Key(),"history.undo")&&Key().Hash==seed.Key.Hash,
                "three undo restore seed");
        }
        return count;
    }
}
