namespace AStudio;

// Pure input-model checks. No native windows, pointer injection, screen capture,
// or chart output. The only file written is the report, once, under RunRoot.
internal static class DeskPixelProof
{
    const int Width=4,Divisions=4;
    const long Span=3840;
    const string TableHash="97063615bed89b950c98717f35f2fc27de3270fa2e6266dd3b017d60812f763b";
    // Pinned A03 results/local.csv: independent bytes of append/turn and x-only
    // moves. These expectations are independent from the current gesture output.
    static readonly Dictionary<string,string> Golden=new(StringComparer.Ordinal){
        ["BA@2"]="b6ff0125d6c951a694c478195aa1259a746863b540e2754fcc0c203211ed4327",
        ["BA@8"]="597c1eeb108c4df5232322e62af339cdba5547f795ee7a75d80d09c6768ef533",
        ["BL@2"]="ceef3079aeae8b18f69e7321552750c237955248f2b920ae1c13378b409f9ad4",
        ["BL@8"]="09eaa32fc7ad60b4542b1b41a73327f981ef4d12a6322e39d36d0abb4b0123af",
        ["BR@2"]="1ed4e50f23a41757e648d4082c9c4af678c7e60001340b1e4ecf857653e32a9b",
        ["BR@8"]="0c47ac01dcb304f95383fd6d87a92b393fe46d8161b0bb7f63b5ebfd43b6ba09",
        ["GA@2"]="4ab7eb1769a111e3ca65707c9f7e1a8f0ac65cbbdf109ae4ffa737a132d8121c",
        ["GA@8"]="f54d046400283a52be8342be45fa5f0418de37e177a39d039bb0b0ca50cadb46",
        ["GL@2"]="789137d18c1156565a4dfad561c58b64f7a8c39ad5805cc8538a3f7b68860bd6",
        ["GL@8"]="4c3bcbc623ab731e9ddc47a500476df04c27033af3b1cb5f5352425b352f6f38",
        ["GR@2"]="998adf7cfc050f1a65fd976b6e6a5a990ae9e1e4eadacf8ee0a679287de17639",
        ["GR@8"]="3440e2dce169f63f5e818fad783751cc6ff878cc205fe959bccb4cf854ec2236",
        ["TA@2"]="e3d1cde6d85b06f1e44639f58fc2e4ed15b6421c5eebabcb8be1f121c9163337",
        ["TA@8"]="4e401038246134f0b6114bc0e205d88e417ea860ae5f23e3136c9445106eb897",
        ["TL@2"]="0e9aa3e2b3d28c9f77addb836714fee5409e079cb10feea1a8cf922a6afef4a6",
        ["TL@8"]="f3d90a6415dd49bde0e8d2392322aa2f659f8ca635149c31b7a2eab01349c88e",
        ["TR@2"]="3270032bc43b1da1eebb87a37a75a8de5ec24482944591fbd6e1bb9c85af2b2a",
        ["TR@8"]="7f6a11e3a080f7774b4e84f18a992a92b63d8eca3c11f1e4a86f59f14881a0be",
    };

    readonly record struct SizeDip(int W,int H);
    readonly record struct Target(int Xpx,int Ypx,double Xdip,double Ydip)
    {
        internal CanvasPixel Pixel=>new(Xdip,Ydip);
    }
    static void Need(bool good,string label){
        if(!good)throw new InvalidDataException("A16 pixel proof · "+label);
    }

    // Compute the targets from the layout contract, not Viewport.Project.
    // Avalonia supplies DIPs. Round the host's device pixels once, then map back.
    static Target TargetAt(SizeDip size,double scale,int lane){
        double x=88+(size.W-193)*(lane+.5)/16;
        double y=size.H-62-(size.H-96)*.25;
        int px=checked((int)Math.Round(x*scale,MidpointRounding.AwayFromZero));
        int py=checked((int)Math.Round(y*scale,MidpointRounding.AwayFromZero));
        return new(px,py,px/scale,py/scale);
    }
    static void Edges(Viewport view,double scale){
        var first=view.Scroll(-1_000_000_000);
        var last=view.Scroll(1_000_000_000);
        Need(first.Origin==0 && last.Far==1_000_000_000,"scroll clamps");
        Need(first.Scroll(-120).Origin==first.Origin && last.Scroll(120).Far==last.Far,"scroll beyond both limits");
        foreach(var p in new[]{first,last}){
            double left=Math.Ceiling(p.Left*scale)/scale;
            double right=(Math.Ceiling(p.Right*scale)-1)/scale;
            double top=Math.Ceiling(p.Top*scale)/scale;
            double bottom=Math.Floor(p.Bottom*scale)/scale;
            Need(p.Point(new(left,top)).Lane==0 && p.Point(new(right,bottom)).Lane==15,"first and last lanes");
            Need(!p.Contains(new(left-1/scale,top)) && !p.Contains(new(right+1/scale,bottom)) &&
                 !p.Contains(new(left,top-1/scale)) && !p.Contains(new(right,bottom+1/scale)),"outside edges");
            Need(p.Tick(top)<=p.Far && p.Tick(bottom)>=p.Origin && p.Tick(top)>p.Tick(bottom),"visible tick interval");
        }
    }
    static object Route(byte[] source,string layout,Variant direction,SizeDip size,double scale){
        var doc=new Document(source);
        var start=doc.View;
        long origin=layout=="B"?15360:13440,tick=origin+960;
        var view=new Viewport(doc,size.W,size.H,1,origin,Span);
        var router=new InputRouter(doc);
        var control=router.Control;
        var add=TargetAt(size,scale,2);
        var select=TargetAt(size,scale,3);
        var move=TargetAt(size,scale,9);
        var auto=new Shape(Variant.FlickAuto,tick,2,Width);
        var turned=auto with{Kind=direction};
        var moved=turned with{X=8};
        string tag=$"{layout} {turned.Dir} {size.W}x{size.H} @{scale:F3}";
        int revision=0;
        var trace=new List<object>();
        var chain=new List<Shape?>{null,auto};
        if(direction!=Variant.FlickAuto)chain.Add(turned);
        chain.Add(moved);
        void Check(string action,int depth,int redo){
            var frame=doc.View;
            var n=chain[depth];
            string expected=n==null?LabFiles.SeedHash(layout):Golden[$"{layout}{n.Dir}@{n.X}"];
            Need(frame.Key.Hash==expected && frame.Key.Revision==revision &&
                frame.UndoCount==depth && frame.RedoCount==redo && frame.Dirty==(depth>0) &&
                frame.Items.Length==39+(n==null?0:1) && frame.Layout==layout &&
                (n==null||frame.Items[39].Reference?.Short==n) &&
                control.Preview.IsEmpty && control.Selection.IsEmpty && !router.Captured,tag+" "+action);
            trace.Add(new{action,revision,undo=depth,redo,hash=expected,direction=n?.Dir,x=n?.X});
        }
        void Button(string name)=>Need(router.Button(doc.View.Key,name),tag+" "+name);
        void MustReject(Variant blocked,string code){
            try{router.Configure(blocked,Width,Divisions);}
            catch(ChartEditException e) when(e.Code==code){return;}
            throw new InvalidDataException(tag+" direct insert allowed "+blocked);
        }
        Check("open",0,0);
        Edges(view,scale);
        MustReject(Variant.Flick,"N_CREATE");
        MustReject(Variant.FlickLeft,"FLICK_STEPS");
        MustReject(Variant.FlickRight,"FLICK_STEPS");
        router.Configure(Variant.FlickAuto,Width,Divisions);
        Button("tools.place");
        var zoom=view.Zoom(2,add.Ydip);
        Need(Math.Abs(zoom.Tick(add.Ydip)-view.Tick(add.Ydip))<1e-6 &&
            zoom.Point(add.Pixel,Divisions)==new ChartPoint(tick,2),tag+" zoom anchor");
        Need(view.Point(add.Pixel,Divisions)==new ChartPoint(tick,2),tag+" snapped pointer");
        // A resize/scroll during capture must not silently place a stale object.
        long stale=router.BeginPixel(start.Key,view,add.Pixel);
        Need(stale!=0 && !router.EndPixel(stale,view.Scroll(120),add.Pixel) &&
            !router.EndPixel(stale,view,add.Pixel) && doc.View==start && !router.Captured &&
            control.Preview.IsEmpty,tag+" changed viewport");
        long placing=router.BeginPixel(start.Key,view,add.Pixel);
        Need(placing!=0 && control.Preview.Single().After==auto && doc.View==start,tag+" placement preview");
        Need(router.EndPixel(placing,view,add.Pixel),tag+" release placement");
        revision++;Check("add A",1,0);
        Button("tools.select");
        var added=doc.View;
        long hit=router.BeginPixel(added.Key,view,select.Pixel);
        Need(hit!=0 && router.EndPixel(hit,view,select.Pixel) &&
            control.Selection.SequenceEqual(new[]{39}) && doc.View==added,tag+" selection");
        int depth=1;
        if(direction!=Variant.FlickAuto){
            control.Turn(direction);
            revision++;Check("turn "+turned.Dir,++depth,0);
        }
        var before=doc.View;
        long drag=router.BeginPixel(before.Key,view,select.Pixel);
        Need(drag!=0 && router.UpdatePixel(drag,view,move.Pixel) && doc.View==before &&
            control.Preview.Single()==new Change(39,turned,moved),tag+" horizontal preview");
        Need(router.EndPixel(drag,view,move.Pixel) && !router.EndPixel(drag,view,move.Pixel),tag+" single release");
        revision++;Check("X2 to X8",++depth,0);
        for(int i=depth-1;i>=0;i--){Button("history.undo");revision++;Check("undo",i,depth-i);}
        for(int i=1;i<=depth;i++){Button("history.redo");revision++;Check("redo",i,depth-i);}
        Need(doc.Meter==(revision,revision),tag+" preview or selection built bytes");
        return new{layout,direction=turned.Dir,origin,range=Span,tick,width=Width,divisions=Divisions,
            canvasWidthDip=size.W,canvasHeightDip=size.H,deviceScale=scale,add,select,dragFrom=select,dragTo=move,
            selectedIndex=39,rawTick=view.Tick(add.Ydip),trace};
    }
    internal static void Test(string directory){
        LabFiles.GuardFolder(directory);
        var runs=new List<object>();
        SizeDip[] sizes=[new(320,180),new(471,253),new(640,360),new(821,487),new(1024,624)];
        double[] scales=[1,1.25,1.5,1.75,2];
        foreach(var layout in new[]{"B","T","G"}){
            var source=LabFiles.Source(layout);
            foreach(var size in sizes)
            foreach(double scale in scales)
            foreach(var direction in new[]{Variant.FlickAuto,Variant.FlickLeft,Variant.FlickRight})
                runs.Add(Route(source,layout,direction,size,scale));
            Need(LabFiles.Digest(source)==LabFiles.SeedHash(layout),"unchanged template "+layout);
        }
        LabFiles.Write(Path.Combine(directory,"pixel-proof.json"),new{
            verdict="PASS",production="LOCKED",formalCells=0,native=false,
            coordinateSpace="Canvas-local. Xpx/Ypx integer device pixels. Xdip/Ydip = pixel / deviceScale. Viewport DPI=1.",
            reference="a-matrix-03/results/local.csv",referenceSHA256=TableHash,referenceStates=Golden.Count,
            cases=runs.Count,canvasSizes=sizes,scales,runs});
    }
}
