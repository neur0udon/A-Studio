namespace AStudio;

internal static partial class DeskCommands
{
    internal static void Test(string directory){
        LabFiles.GuardFolder(directory);
        var layouts=new[]{"B","T","G"}.Select(Exercise).ToArray();
        LabFiles.Write(Path.Combine(directory,"desk-commands.json"),new{
            verdict="PASS",production="LOCKED",formalCells=0,checks=layouts.Sum(x=>x.Checks),layouts
        });
    }

    sealed record Result(string Layout,int Checks,int Revisions,int Refusals,string First,string Last,
        SortedDictionary<string,int> Rejected);

    static Result Exercise(string layout){
        var doc=new Document(LabFiles.Source(layout));
        var router=new InputRouter(doc);
        var c=router.Control;
        int count=0;
        var rejected=new SortedDictionary<string,int>(StringComparer.Ordinal);
        void Need(bool ok,string step){
            if(!ok)throw new InvalidDataException($"{layout} 桌面命令检查失败，{step}");
            count++;
        }
        void Do(string id)=>Need(Execute(router,doc,id),id);
        Shape At(int index)=>doc.View.Items[index].Reference?.Short??throw new InvalidDataException("物件不可写");
        void Reject(string code,Action action){
            var before=doc.View;var selection=c.Selection;var preview=c.Preview;var tool=router.Tool;
            try{action();}
            catch(ChartEditException ex)when(ex.Code==code){
                Need(ReferenceEquals(before,doc.View)&&c.Selection==selection&&c.Preview==preview&&router.Tool==tool,code+" 原子拒绝");
                Need(ex.Message.Any(ch=>ch is >= '\u3400' and <= '\u9fff'),code+" 中文说明");
                rejected[code]=rejected.GetValueOrDefault(code)+1;
                return;
            }
            throw new InvalidDataException($"{layout} 未按预期拒绝 {code}");
        }
        void Block(string code,string id)=>Reject(code,()=>Do(id));

        var first=doc.View;
        Need(!Execute(router,doc,"other.feature")&&doc.View==first,"未知命令交还宿主");
        foreach(var pair in new[]{("place",EditTool.Place),("box",EditTool.Box),("width",EditTool.Width),
                                  ("erase",EditTool.Erase),("select",EditTool.Select)}){
            Do(pair.Item1);Need(router.Tool==pair.Item2&&doc.View==first,"切换工具不写入");
        }
        Block("HISTORY","undo");Block("HISTORY","redo");Block("ANCHOR","paste");
        Block("EMPTY","editable");Block("EMPTY","x:6");
        Block("BOUNDS","width:17");Block("BOUNDS","width:-1");Block("BOUNDS","x:16");
        Block("BOUNDS","tick:1000000001");Block("BOUNDS","select:39");
        Block("TYPE","turn:11");Block("TYPE","turn:ExLeft,ExRight");Block("TYPE","turn:OI");
        var other=new InputRouter(new Document(LabFiles.Source(layout)));
        Reject("STALE",()=>Execute(other,doc,"place"));
        var initialN=At(2);
        Do("select:2");
        Block("N_CREATE","copy");Block("N_EXISTING","width:3");Block("N_EXISTING","up");
        Block("N_EXISTING","turn:FlickAuto");
        Do("left");
        Need(At(2)==(initialN with{X=initialN.X-1}),"存量 N 只改横向");
        Reject("STALE",()=>Execute(router,doc,first.Key,"select:2"));
        Do("history.undo");Need(doc.View.Key.Hash==first.Key.Hash&&c.Selection.IsEmpty,"历史清空旧引用");
        Do("history.redo");Do("undo");
        Do("select:0");Block("PROTECTED","editable");
        c.Append(3,1);Block("PROTECTED","delete");Block("PROTECTED","copy");Block("PROTECTED","mirror");
        Do("editable");Need(c.Selection.SequenceEqual(new[]{3,1}),"显式排除只读项，保留锚点顺序");
        Do("copy");
        Do("select:2");Block("N_CREATE","selection.copy");
        router.Configure(Variant.ExUp,4,4);
        router.Anchor(new(23011,1));
        Do("selection.paste");
        Need(At(39)==(At(3) with{Tick=23040,X=1})&&
             At(40)==(At(1) with{Tick=23040+At(1).Tick-At(3).Tick,X=1+At(1).X-At(3).X}),"剪贴板首项吸附并保持间隔");
        Block("LANE_OVERLAP","paste");
        var pasted=doc.View;
        c.Select(39,40);
        Do("x:3");
        Need(At(39).X==3&&At(40).X==9,"按首项横移");
        c.Select(39,40);Do("tick:28001");
        Need(At(39).Tick==28001&&At(40).Tick==28001+At(1).Tick-At(3).Tick,"精确拍点不二次吸附");
        Do("undo");Do("undo");
        Need(doc.View.Key.Hash==pasted.Key.Hash,"组合锚点撤销");
        c.Select(39,40);
        Block("KIND","turn:ExRight");Block("BOUNDS","x:14");
        doc.Inject(2);
        try{Block("INJECTED","right");}
        finally{doc.Inject(0);}
        Need(doc.View.RedoCount==2&&doc.View.Key.Hash==pasted.Key.Hash,"拒绝保留重做分支");
        Do("selection.delete");Need(doc.View.Key.Hash==first.Key.Hash&&doc.View.RedoCount==0,"新分支精确恢复模板");

        router.Configure(Variant.FlickAuto,4,4);Do("tools.place");
        long token=router.Begin(doc.View.Key,new(30240,2));
        Block("CAPTURE","undo");Block("CAPTURE","turn:FlickLeft");Block("CAPTURE","clear");
        Need(router.End(token,new(30240,2))&&At(39).Kind==Variant.FlickAuto,"放置 A");
        var auto=doc.View;
        Do("select:39");Block("N_CREATE","turn:Flick");
        Do("turn:FlickLeft");
        Need(At(39).Kind==Variant.FlickLeft&&doc.View.UndoCount==auto.UndoCount+1,"A 后改向 L");
        Do("undo");Need(doc.View.Key.Hash==auto.Key.Hash,"撤销改向回到 A");
        Do("select:39");Do("turn:FlickRight");
        Need(At(39).Kind==Variant.FlickRight,"A 后改向 R");
        Do("select:39");Do("mirror");
        Need(At(39)==new Shape(Variant.FlickLeft,30240,10,4),"镜像与方向");
        Do("select:39");Do("width:6");
        Need(At(39).Width==6,"宽度右边界");Do("select:39");Block("BOUNDS","width:7");
        c.PreviewMove(0,-1);Block("PREVIEW","selection.clear");c.Cancel();
        Do("clear");Need(c.Selection.IsEmpty,"清空选区");
        router.Context(EditMode.Text);Block("FOCUS","undo");Block("FOCUS","select:39");
        router.Context(EditMode.Canvas);Do("select:39");Do("delete");
        Need(doc.View.Key.Hash==first.Key.Hash,"新键删除恢复起始内容");
        c.Select(1,2,3);Do("delete");
        if(layout=="B")Do("place");
        else{Block("TAIL","place");Block("TAIL","tools.place");}
        Do("undo");Do("select");
        Need(doc.View.Key.Hash==first.Key.Hash&&c.Selection.IsEmpty&&doc.History().Length==doc.View.Key.Revision,
            "模板和历史完整");
        return new(layout,count,doc.View.Key.Revision,rejected.Values.Sum(),first.Key.Hash,doc.View.Key.Hash,rejected);
    }
}
