namespace AStudio;

internal sealed partial class DesktopWindow {
    string MirrorHint813()=>session.Router.Keys["selection.mirror"]==null?"":$" · {PlayHint("selection.mirror")} 镜像";

    static PenNode Reflect813(PenNode node){
        if(node.CenterX==null)return node with{X=16-node.Width-node.X};
        double center=Math.Round(16-node.AxisX,6);
        int left=Math.Clamp((int)Math.Floor(center-node.Width*.5),0,16-node.Width);
        // Preserve the raw encoding width, guide flags and destination easing.
        return node with{X=left,CenterX=center};
    }
    static InkPath MirrorPath813(InkPath path){
        string pen=path.Pen;
        if(ArrowGlyph.Valid(pen))pen=ArrowGlyph.Code(ArrowGlyph.Rise(pen),2-ArrowGlyph.Side(pen));
        byte? effect=path.TapEffectR8 switch{5=>6,6=>5,11=>12,12=>11,_=>path.TapEffectR8};
        var nodes=Array.ConvertAll(path.Nodes,Reflect813);
        if(pen==path.Pen&&effect==path.TapEffectR8&&nodes.AsSpan().SequenceEqual(path.Nodes))return path;
        var next=path with{Pen=pen,TapEffectR8=effect,Nodes=nodes};
        next.Validate();
        if(Center813.PathChange(path,next) is {} issue)throw new InvalidOperationException(issue);
        return next;
    }

    static InkPath MirrorPiece813(InkPath v,RunsR5.Run run,InkPath part){
        if(v.Pen!="crush"||v.CrushInterval==0)return part;
        if(v.CrushInterval is not uint interval){
            // Pieces gives each run its own node array. The shared vertex
            // still plays on the preceding tail, even if that tail stays put.
            if(run.First!=0)part.Nodes[0]=part.Nodes[0] with{Guide=true};
            return part;
        }
        // A new clock would always fire on its head. Keep the original
        // clock on the first run only, and require it to own every hit.
        if(run.First!=0)return part with{CrushInterval=0};
        var clock=new CrushRunR8(v.First,v.Last,interval);
        if(clock.AtOrAfter(part.Last,false)!=long.MaxValue)
            throw new InvalidOperationException("分段镜像会改变 Air Crush 的周期判定。请选中整条线。选区已保留。");
        // An exact hit uses the final vertex of a same-tick bend.
        if(!CornerR5.LastAt(v.Nodes,run.End)&&clock.AtOrAfter(part.Last,true)==part.Last)
            throw new InvalidOperationException("在同拍转折处拆分会移动 Air Crush 判定。请选中整条线。选区已保留。");
        return part;
    }

    void MirrorSelection813(){
        if(RoadCaptured||Rolling||trail!=null||sliceTick!=null||fillStart108!=null)return;
        FlushCoord110();
        if(invalidCoord110&&coords110!=null)throw new InvalidOperationException("请先检查音符参数。");
        var group=GatherBatch81(false,true);
        if(group.Loose.Length!=0)
            throw new InvalidOperationException("Action 依附在线上，请连同所属线段一起选中。选区已保留。");
        foreach(var r in group.Rows)if(r.Style.Units%1_000_000!=0)
            throw new InvalidOperationException($"{r.Key.Tick} t · {Center813.Problem(r.Left+r.Key.Width*.5,r.Key.Width)}请先调整旧谱坐标。");
        bool native=group.Rows.Any(r=>Controller.MirrorShape81(r.Key)!=r.Key);
        foreach(var r in group.Rows)if(road.Grid91.X(16-r.Left-r.Key.Width*.5,r.Key.Width) is {} reason)
            throw new InvalidOperationException($"{r.Key.Tick} t · {reason}");
        var styles=group.Rows.Where(r=>r.Style.Lean!=0||r.Style.Units!=0).Select(r=>
            new PathBook.OffsetR6(r.Index,-r.Style.Units){Lean=-r.Style.Lean,Inverted=r.Style.Inverted}).ToArray();
        var moved=Array.ConvertAll(group.Items,MirrorPath813);
        for(int i=0;i<moved.Length;i++)if(road.Grid91.Change(group.Items[i],moved[i]) is {} issue)throw new InvalidOperationException(issue);
        if(!native&&styles.Length==0&&moved.AsSpan().SequenceEqual(group.Items)){
            RoadReport("选中音符均在中线上，位置与方向不变。");
            return;
        }
        int[] rows=group.Rows.Select(r=>r.Index).ToArray();
        InkPath[] put=[..moved,..group.Remains];
        PathBook.OffsetR6[]? offsets=styles.Length==0?null:styles;
        CloseCoord110();CloseArrowMenu();ResetPile();
        if(native)CommitBatchRows813(group,new(EditKind.Mirror),"batch-mirror",put,offsets,rows);
        else SavePaths81("edit",put,[],false,offsets);
        SelectBatch813(rows,moved,[]);
        RoadReport($"已沿中心 X 8 左右镜像 · {PlayHint("history.undo")} 撤销");
    }
}
