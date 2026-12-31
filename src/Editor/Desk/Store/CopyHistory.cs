namespace AStudio;

internal static partial class DeskExports
{
    internal sealed record Transfer(string Journal,string Payload,int Revision,int Undo,int Redo,bool Dirty);
    internal sealed record Incoming(DeskSeeds.SourcePlan Plan,byte[] Origin,Document? Rebuilt,Transfer? Transfer){
        internal PathBook.Layer? Layer {get;init;}
        internal string? MargreteSource {get;init;}
        internal int? FixedR8 {get;init;}
        internal ProjectPack813.Info? Project {get;init;}
        internal string? Picked813 {get;init;}
    }
    // Decode the V1 receipt canonically. The chart, operation list, format,
    // counts and exact source must all agree, even for an empty journal.
    internal static Incoming Rebuild(string name,byte[] chart,byte[] journal,byte[]? attached){
        var r=Decode(journal);
        Require(r.history!=null&&r.revision==r.history.Length&&r.document!=Guid.Empty&&
            r.layout is "B" or "T" or "G"&&r.chart==name&&r.size==chart.Length&&
            LabFiles.Digest(chart)==r.sha256&&(r.revision>0||!r.dirty),"日志的名称、修订或谱面摘要不符");
        string? builtIn=DeskSeeds.KnownOrigin(r.layout,r.sourceSHA256);
        Require((builtIn==null)==(attached!=null),builtIn==null?"缺少与日志同名的 .origin 起始副本":"内置来源不应另带 .origin 文件");
        byte[] seed=attached??DeskSeeds.Open(builtIn!);
        Require(LabFiles.Digest(seed)==r.sourceSHA256,"起始副本与日志的来源摘要不符");
        var plan=DeskSeeds.ExamineOrigin(seed);
        Require(plan.Layout==r.layout,"日志与起始格式不同");
        string prefix=$"desk-{plan.Id}-r{r.revision:D6}-";
        Require(name.StartsWith(prefix,StringComparison.Ordinal)&&name.EndsWith(".mgxc",StringComparison.Ordinal)&&
            name.Length==prefix.Length+37&&Guid.TryParseExact(name.AsSpan(prefix.Length,32),"N",out var suffix)&&
            suffix!=Guid.Empty&&name==prefix+suffix.ToString("N")+".mgxc","请保留整组原始文件名");
        // In a fresh process the origin is not registered yet. This replay
        // is read-only and needs no permanent entry in the source catalog.
        var replay=Document.Working(seed);
        foreach(var item in r.history!)replay.Replay(item);
        var f=replay.View;
        var expected=ProjectReceipt(name,f,plan.Hash,chart.Length,r.document,r.dirty,replay.History());
        Require(Encode(expected).AsSpan().SequenceEqual(journal)&&replay.Snapshot(f.Key).AsSpan().SequenceEqual(chart),
            "逐步重放与导出谱面、修订或撤销记录不同");
        if(DeskSeeds.IsCopy(plan.Id))DeskSeeds.VerifySourceRows(plan,seed,chart,f);
        else DeskSeeds.Verify(plan.Id,chart);
        return new(plan,seed,replay,new(LabFiles.Digest(journal),r.sha256,r.revision,r.undo,r.redo,r.dirty));
    }
    static Receipt ProjectReceipt(string name,Frame f,string origin,int size,Guid document,bool dirty,Entry[] history){
        bool binary=f.Layout=="B";int rows=f.ShortRows;
        return new(1,name,f.Layout,!binary&&rows==0?"V2":f.Layout,
            binary?"MGXC/4":"MGCF0/V2",binary||rows==0?null:f.Layout=="T"?11:10,
            rows,origin,f.Key.Hash,size,document,f.Key.Revision,dirty,
            f.UndoCount,f.RedoCount,history,"LOCKED",0);
    }
}

// An incoming history can extend the exact committed prefix or match it.
// No replacement of older, newer or divergent commits is allowed.
internal sealed partial class Vault
{
    internal Stamp CanExtend(Document incoming)=>InspectHistory816(incoming,false);
    internal Stamp InspectHistory816(Document incoming,bool project){
        var stamp=VerifyArchive();
        var live=Doc;
        if(live.View.Dirty||live.View.Key.Revision!=stamp.Revision)
            throw new ChartEditException("IMPORT","当前草稿还有更改，请先保存，再重新预检");
        var local=live.History();
        var offered=incoming.History();
        // An undo/redo round trip appends journal entries even when it
        // restores exactly the exported frame. Never replace the longer log.
        bool roundTrip=project&&local.Length>offered.Length&&
            live.View.Key.Hash==incoming.View.Key.Hash&&live.View.UndoCount==incoming.View.UndoCount&&
            live.View.RedoCount==incoming.View.RedoCount&&SamePrefix(offered,local)&&
            local.Skip(offered.Length).All(e=>e.Mode is "undo" or "redo");
        if(incoming.SourceHash!=owner.Source||incoming.View.Layout!=owner.Layout||
            !roundTrip&&!SamePrefix(local,offered))
            throw new ChartEditException("IMPORT","本地历史更新或已分叉。请用新的独立工作台恢复这组文件。");
        return stamp;
    }
    internal Document Extend(Document next,Stamp? expected){
        var prior=Doc;
        prior.Exclusive(()=>{
            Idle();
            var stamp=CanExtend(next);
            if(Doc!=prior||(expected==null?stamp.Generation!=1||stamp.Revision!=0:expected!=stamp))
                throw new ChartEditException("IMPORT","预检后本地历史发生变化，请重新核对");
            if(stamp.Revision==next.View.Key.Revision){
                if(stamp.Chart!=next.View.Key.Hash)throw Invalid();
                return;
            }
            // Build the new session off to the side. A failed flush cannot
            // strand a half-replayed history in a live editor tab.
            Doc=next;
            try{Save();}
            catch{Doc=prior;throw;}
        });
        return Doc;
    }
}

internal sealed partial class DeskStore
{
    T ReadSet<T>(string name,Func<DeskExports.Incoming,T> accept,bool editable=false,
        string? picked=null,ProjectPack813.Contents? captured=null){
        if(IsProject813(name)){
            if(editable)throw new InvalidDataException("整合工程会直接恢复，无需转换。");
            // Decoding may take time. Pin the selected file again through registration
            // and compare it with the exact snapshot used for the music and layers.
            return WithProject91(name,picked,stream=>{
                if(captured!=null&&!ProjectPack813.SamePackage91(stream,captured.Meta))
                    throw Conflict("预检后工程已改变，请重新预检。");
                return accept(InspectProject813(captured??ProjectPack813.Read(stream),picked));
            });
        }
        if(captured!=null)throw new InvalidDataException("请选择 .astudio 工程。");
        return ReadChart91(name,picked,editable,BinaryOnly,(data,_)=>accept(data));
    }
    // The chooser and inbox share the same replay and conversion rules. Only
    // the file access differs. No selected path is used as a workspace path.
    static T ReadChart91<T>(string name,string? picked,bool editable,bool binaryOnly,
        Func<DeskExports.Incoming,byte[]?,T> accept){
        if(!ChartFile(name))throw new InvalidDataException("请选择 .mgxc 谱面或 .astudio 工程。");
        string log=Path.ChangeExtension(name,".journal.json"),origin=DeskExports.OriginPath(name);
        string layerName=Path.ChangeExtension(name,".paths.json");
        T Inspect(byte[] chart,byte[]? layer,byte[]? journal,byte[]? seed){
            if((binaryOnly||picked!=null)&&!MargreteBinary.IsBinary(chart))
                throw new InvalidDataException("请选择由 Margrete 保存的 MGXC/4 谱面。源文件已保留。");
            if(editable){
                if(layer!=null||journal!=null||seed!=null)
                    throw new InvalidDataException("已随附工程文件，请取消转换，按工程直接恢复。");
                var converted=EditableMargreteR8.ConvertCopy(chart);
                return accept(new(converted.Plan,converted.Seed,null,null){
                    MargreteSource=converted.NativeHash,FixedR8=converted.Kept,Picked813=picked,
                    Layer=PathBook.Inspect(converted.Layer,converted.Plan.Hash)
                },converted.Layer);
            }
            if((layer==null||journal==null||seed==null)&&MargreteBinary.TagsR8(chart).Editable)
                throw new InvalidDataException("这是分层工程的底稿。请附带同名 .paths.json、.journal.json、.origin，或用「互通」生成单份谱面。");
            DeskExports.Incoming incoming;
            if(journal==null){
                if(seed!=null)throw new InvalidDataException("发现 .origin 起始副本，但缺少同名日志，未按单谱导入");
                // A project with a sidecar is already bound to the exact file hash.
                // Only a bare native file may require a reversible working view.
                var working=layer==null?MargreteBinary.Prepare(chart):chart;
                incoming=new(DeskSeeds.Examine(working),working,null,null){
                    MargreteSource=ReferenceEquals(chart,working)?null:LabFiles.Digest(chart)
                };
            }else incoming=DeskExports.Rebuild(name,chart,journal,seed);
            var extra=layer==null?null:incoming.Rebuilt!=null?
                PathBook.InspectProject(layer,incoming.Plan,incoming.Rebuilt.View):
                PathBook.Inspect(layer,LabFiles.Digest(chart));
            return accept(incoming with{Layer=extra,Picked813=picked},layer);
        }
        if(picked!=null)return ReadPickedChart91(picked,name,layerName,log,origin,Inspect);
        return ReadInbox(name,chart=>{
            string folder=Inbox;
            T Optional(string side,Func<byte[]?,T> read,int limit=VaultFiles.Limit){
                string? actual=Directory.EnumerateFileSystemEntries(folder,side).SingleOrDefault();
                if(actual==null)return read(null);
                if(actual!=Path.Combine(folder,side))throw new InvalidDataException("配套文件名与谱面不一致");
                return PinnedRead(folder,side,read,limit);
            }
            return Optional(layerName,layer=>Optional(log,journal=>
                Optional(origin,seed=>Inspect(chart,layer,journal,seed))),PathBook.Capacity-2048);
        });
    }
    Vault.Stamp CheckPrefix(string id,Document incoming,bool project,PathBook.Layer? layer){
        Vault.Stamp Inspect(Vault vault){
            var stamp=vault.InspectHistory816(incoming,project);
            if(project||layer!=null){
                var candidate=stamp.Revision>=incoming.View.Key.Revision?vault.Doc:incoming;
                PathBook.CheckProjectTarget816(id,candidate,layer);
            }
            return stamp;
        }
        if(opened.TryGetValue(id,out var live)){
            VerifyBytes(live.Receipt,live.Identity);
            return Inspect(live.Vault);
        }
        if(DeskSeeds.IsCopy(id))LoadCopy(Path.Combine(root,"track-"+id),id);
        using var check=Vault.Open(root,id,DeskSeeds.Open(id));
        var stamp=Inspect(check);
        var identity=new{Schema=1,Layout=id,Source=incoming.SourceHash,First=stamp.First};
        string receipt=Path.Combine(root,"opened-"+id+".json");
        LabFiles.GuardFile(receipt);
        using var pin=new FileStream(receipt,FileMode.Open,FileAccess.Read,FileShare.Read,1);
        VerifyBytes(pin,JsonSerializer.SerializeToUtf8Bytes(identity,LabFiles.Json));
        return stamp;
    }
    static Offer SourceOffer91(string name,DeskExports.Incoming data,bool exists,string? first,Vault.Stamp? prior)=>
        new(name,data.Plan,exists,first,data.Transfer,prior){
            Layer=data.Layer,MargreteSource=data.MargreteSource,FixedR8=data.FixedR8,
            Project=data.Project,Picked813=data.Picked813
        };
    Offer DescribeCopy(string name,DeskExports.Incoming data){
        CheckFormat(data.Plan.Id);
        CheckFormat(data.Plan.Layout);
        lock(gate){
            Alive();VerifyBytes(lease,header);
            var slot=InspectSlot(data.Plan);
            var prior=slot.Exists&&data.Rebuilt!=null?
                CheckPrefix(data.Plan.Id,data.Rebuilt,data.Project!=null,data.Layer):null;
            return SourceOffer91(name,data,slot.Exists,slot.First,prior);
        }
    }
    internal Offer PreviewCopy(string name){
        if(!AllowInbox)throw new InvalidDataException("命名草稿请使用原有的迁入入口");
        return ReadSet(name,data=>DescribeCopy(name,data));
    }
    internal Offer PreviewEditableR8(string name){
        if(!AllowInbox)throw new InvalidDataException("命名草稿请使用原有的迁入入口");
        return ReadSet(name,data=>DescribeCopy(name,data),true);
    }
    internal Document StartCopy(Offer offer)=>StartWithRoute(offer,null);
    internal Document StartWithRoute(Offer offer,Action<Document>? prepare,ProjectPack813.Contents? captured=null){
        if(!AllowInbox)throw new InvalidDataException("不能在命名草稿中附加独立起点");
        return ReadSet(offer.Name,data=>{
            lock(gate){
                var plan=data.Plan;
                if(DescribeCopy(offer.Name,data)!=offer)
                    throw Conflict("预检后文件或工作台已改变，请重新预检");
                if(opened.TryGetValue(plan.Id,out var live)){
                    if(!offer.Existing||live.Vault.Doc.SourceHash!=plan.Hash)
                        throw Conflict("已打开的工作台与预检副本不符");
                    VerifyBytes(live.Receipt,live.Identity);
                    live.Vault.VerifyArchive();
                }
                if(DeskSeeds.IsCopy(plan.Id))DeskSeeds.Install(plan,data.Origin);
                // Rebuild again with the registered track to include its exact
                // export-name length in the history budget of the adopted session.
                Document? prepared=null;
                if(data.Rebuilt!=null&&!(data.Project!=null&&offer.Prior is {} retained&&
                    retained.Revision>data.Rebuilt.View.Key.Revision)){
                    prepared=Document.Working(data.Origin);
                    foreach(var entry in data.Rebuilt.History())prepared.Replay(entry);
                    var f=prepared.View;
                    if(f.Ledger.Track!=plan.Id||f.Key.Hash!=data.Rebuilt.View.Key.Hash||
                       !f.Ledger.CanExport(false)||f.Ledger.Compact>VaultFiles.Limit)
                        throw Conflict("恢复后的来源、历史或容量不符");
                }
                Document? staged=null;
                Document Candidate(Document doc)=>prepared!=null&&doc.View.Key.Revision!=prepared.View.Key.Revision?prepared:doc;
                void Stage(Document doc){
                    if(staged!=null||doc.SourceHash!=plan.Hash)throw Conflict("待打开的稿件与预检不一致");
                    var target=Candidate(doc);
                    var prior=target.View;
                    prepare!(target);
                    if(!ReferenceEquals(prior,target.View))throw Conflict("准备操作时文档发生变化");
                    staged=target;
                }
                var doc=OpenCore(plan.Id,plan,offer.First,beforeRegister:prepare==null?null:Stage);
                if(doc.SourceHash!=plan.Hash)throw Conflict("草稿的起始副本与本次预检不同");
                if(prepare!=null){
                    if(staged==null)Stage(doc);
                    if(!ReferenceEquals(staged,Candidate(doc)))throw Conflict("准备登记与当前文档不匹配");
                }
                if(prepared==null)return doc;
                try{return opened[plan.Id].Vault.Extend(prepared,offer.Prior);}
                catch(Exception ex)when(!offer.Existing&&ex is not OutOfMemoryException){
                    throw new IOException("已登记起点 r0，后续历史未确认。请保留整组文件，重新预检并核对当前修订。"+ex.Message,ex);
                }
            }
        },offer.FixedR8!=null,offer.Picked813,captured);
    }
}
