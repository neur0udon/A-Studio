using System.Runtime.InteropServices;

namespace AStudio;

// Exercise the public desk boundary. All injected faults stay in new fixtures
// outside the user's desk. A failed run and its damaged artifacts are retained.
internal static class DeskStoreFaults
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateDirectoryW(string path,IntPtr security);

    static string Fresh(string parent,string name){
        LabFiles.GuardFolder(parent);
        string path=Path.Combine(parent,name);
        if(!CreateDirectoryW(path,IntPtr.Zero))throw new IOException("独立故障夹具目录不可创建或已存在");
        LabFiles.GuardFolder(path);
        return path;
    }
    static FileStream OpenFile(string name,FileMode mode,FileAccess access,FileShare share=FileShare.None){
        LabFiles.GuardFile(name);
        var f=new FileStream(name,mode,access,share);
        try{LabFiles.CheckHandle(f);return f;}
        catch{f.Dispose();throw;}
    }
    static byte[] Read(string path){
        using var f=OpenFile(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(f.Length is <1 or >1048576)throw new InvalidDataException("故障夹具文件大小不符");
        var bytes=new byte[(int)f.Length];
        f.ReadExactly(bytes);
        return bytes;
    }
    static string Hash(string path)=>LabFiles.Digest(Read(path));
    static string Folder(string root,string layout)=>Path.Combine(root,"track-"+layout);
    static string Version(string root,string layout,int generation)=>
        Directory.EnumerateFiles(Folder(root,layout),$"v{generation:D8}-*.mgxc").Single();
    static int Count(string root,string layout)=>Directory.EnumerateFiles(Folder(root,layout),"commit-*.json").Count();
    static void Add(Document d,int n)=>new Controller(d).Add(new Shape(Variant.ExUp,30000L+n*480L,n%8,3));

    internal static void Test(string directory){
        if(Path.GetFullPath(directory)!=directory)throw new IOException("请传入规范绝对测试目录");
        LabFiles.GuardFolder(directory);
        var report=Path.Combine(directory,"store-faults.json");
        if(Path.Exists(report))throw new IOException("故障报告已存在");
        var root=Fresh(directory,"store-fault-fixtures");
        var checks=new List<string>();
        var refusals=new List<object>();
        var alterations=new List<object>();
        var orphans=new List<object>();
        void Require(bool ok,string description){
            if(!ok)throw new InvalidDataException("DeskStoreFaults · "+description);
            checks.Add(description);
        }
        void Refuse(string label,string expected,Action run){
            try{run();}
            catch(Exception e)when(e is IOException or ChartEditException or ObjectDisposedException){
                string code=e switch{
                    ChartEditException ce=>ce.Code,
                    ObjectDisposedException=>"DISPOSED",
                    IOException io when (io.HResult&65535) is 32 or 33=>"SHARING",
                    _=>"IO"
                };
                if(code!=expected)throw new InvalidDataException($"{label} 应返回 {expected}，实际 {code}",e);
                refusals.Add(new{label,code});
                checks.Add(label);
                return;
            }
            throw new InvalidDataException("DeskStoreFaults 未拦截 "+label);
        }
        string Relative(string path)=>Path.GetRelativePath(directory,path).Replace('\\','/');
        string Mutate(string path,byte[]? substitute=null){
            if(!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.Ordinal))
                throw new IOException("只允许变更本轮自建故障夹具");
            var before=Read(path);var stamp=File.GetLastWriteTimeUtc(path);
            byte[] bytes=substitute??before.ToArray();
            if(substitute==null)bytes[^1]^=1;
            if(bytes.Length!=before.Length||bytes.AsSpan().SequenceEqual(before))
                throw new InvalidDataException("模拟外改必须同长且内容不同");
            using(var f=OpenFile(path,FileMode.Open,FileAccess.ReadWrite)){
                if(f.Length!=before.Length)throw new IOException("故障夹具已变更");
                f.Write(bytes);f.Flush(true);
            }
            File.SetLastWriteTimeUtc(path,stamp);
            string after=Hash(path);
            Require(after==LabFiles.Digest(bytes)&&File.GetLastWriteTimeUtc(path)==stamp,
                "同长度且同修改时间的内容变化 "+Relative(path));
            alterations.Add(new{file=Relative(path),before=LabFiles.Digest(before),after,size=bytes.Length,modifiedUtc=stamp});
            return after;
        }
        void Publish(string verdict,string? failure=null)=>LabFiles.Write(report,new{
            verdict,production="LOCKED",formalCells=0,count=checks.Count,checks,refusals,
            alterations,orphans,failure
        });

        try{
            // One desk lease and one per-track identity. Neither an occupied
            // instance nor a failed open is allowed to leak its locks.
            var lease=Fresh(root,"lease");
            Document stale;
            using(var a=new DeskStore(lease)){
                stale=a.Open("B");
                var t=a.Open("T");
                Add(stale,1);Add(t,2);
                Refuse("同一目录第二工作台","SHARING",()=>{using var other=new DeskStore(lease);});
                Refuse("同一难度的第二写入器","SHARING",()=>{using var other=Vault.Open(lease,"T",LabFiles.Source("T"));});
                Refuse("活跃难度凭据写锁","SHARING",()=>{
                    using var other=OpenFile(Path.Combine(lease,"opened-B.json"),FileMode.Open,FileAccess.Write,FileShare.ReadWrite);
                });
                Refuse("未打开的难度不能代存其他难度","NOT_OPEN",()=>a.Save("G"));
                Refuse("大小写别名不能定位难度","FORMAT",()=>a.Save("t"));
                Require(Count(lease,"B")==1&&Count(lease,"T")==1&&!Directory.Exists(Folder(lease,"G")),
                    "失败的请求未生成任何额外难度和提交");
                a.Save("T");
                Require(Count(lease,"B")==1&&Count(lease,"T")==2&&stale.View.Dirty&&!t.View.Dirty&&
                    Hash(Version(lease,"T",2))==t.View.Key.Hash,"只发布指定难度且独立核对实物");
                a.Dispose();
                Refuse("关闭后旧保存请求","DISPOSED",a.SaveAll);
                Refuse("关闭后旧打开请求","DISPOSED",()=>a.Open("B"));
            }
            using(var b=new DeskStore(lease)){
                var fresh=b.Open("B");
                Add(stale,3);b.SaveAll();
                Require(fresh.View.Key.Document!=stale.View.Key.Document&&fresh.View.Key.Revision==0&&
                    fresh.View.Key.Hash==LabFiles.SeedHash("B")&&Count(lease,"B")==1&&b.Open("T").View.Key.Revision==1,
                    "丢弃与重开隔离旧会话的后续修改");
            }

            // G's second generation is bad but its newest chart remains valid.
            // The initial all-track preflight must fail before B is published.
            var conflict=Fresh(root,"conflict");
            string oldFile,oldDigest,tip;
            using(var desk=new DeskStore(conflict)){
                var b=desk.Open("B");var g=desk.Open("G");
                Add(g,1);desk.Save("G");Add(g,2);desk.Save("G");
                tip=g.View.Key.Hash;
                Add(b,4);Add(g,3);
                var beforeB=b.View;var beforeG=g.View;
                oldFile=Version(conflict,"G",2);
                oldDigest=Mutate(oldFile);
                Refuse("旧代快照外改阻止整组预检","EXTERNAL",desk.SaveAll);
                Refuse("同一损坏难度不能单独保存","EXTERNAL",()=>desk.Save("G"));
                Require(b.View==beforeB&&g.View==beforeG&&desk.HasUnsaved&&Count(conflict,"B")==1&&
                    Count(conflict,"G")==3&&Hash(Version(conflict,"G",3))==tip,"拒绝后首轨、末轨和最新实物保持原状");
                desk.Save("B");
                Require(!b.View.Dirty&&g.View.Dirty&&Count(conflict,"B")==2,
                    "明确选择未损坏难度仍可独立发布");
            }
            using(var desk=new DeskStore(conflict)){
                Refuse("旧代损坏使工作台拒绝可写重开","RECOVERY",()=>desk.Open("G"));
                Require(desk.Open("B").View.Key.Revision==1&&!desk.HasUnsaved,"坏轨打开失败不污染其余难度");
                using var safe=Vault.Open(conflict,"G",LabFiles.Source("G"));
                Require(safe.RecoveryOnly&&safe.DurableRevision==0&&safe.Doc.View.Key.Hash==LabFiles.SeedHash("G")&&
                    Hash(oldFile)==oldDigest&&Hash(Version(conflict,"G",3))==tip,
                    "只可恢复首个可信前缀，保留损坏代和后续证据");
            }

            // Deliberately transplant valid identities from another track.
            // An intact receipt or owner envelope is not sufficient on its own.
            foreach(bool owner in new[]{false,true}){
                string label=owner?"owner":"receipt";
                string path=Fresh(root,label);
                using(var desk=new DeskStore(path)){desk.Open("T");desk.Open("G");}
                string Token(string layout)=>owner?Path.Combine(Folder(path,layout),"owner.lock"):Path.Combine(path,"opened-"+layout+".json");
                string bad=Mutate(Token("T"),Read(Token("G")));
                using(var desk=new DeskStore(path)){
                    Refuse(label+" 跨难度替换",owner?"SOURCE":"EXTERNAL",()=>desk.Open("T"));
                    Require(desk.Open("G").View.Layout=="G"&&desk.Open("G").View.Key.Hash==LabFiles.SeedHash("G"),
                        label+" 错配不改变来源难度");
                }
                Require(Hash(Token("T"))==bad&&Count(path,"T")==1,label+" 错配拒绝后不覆写登记或追加版本");
            }

            var broken=Fresh(root,"header");
            using(var desk=new DeskStore(broken)){desk.Open("B");}
            string deskFile=Path.Combine(broken,"desk.lock");
            string header=Mutate(deskFile);
            Refuse("工作台标识损坏","EXTERNAL",()=>{using var invalid=new DeskStore(broken);});
            Require(Hash(deskFile)==header&&Count(broken,"B")==1,"损坏标识不重写，失败后释放锁");

            // Simulate a process stopping after its chart and journal have
            // become visible, before the next commit marker exists.
            var uncommitted=Fresh(root,"unpublished");
            string saved,abandoned,chart,journal,logHash;
            using(var desk=new DeskStore(uncommitted)){
                var d=desk.Open("T");Add(d,1);desk.Save("T");saved=d.View.Key.Hash;
                Add(d,2);abandoned=d.View.Key.Hash;
                var stem=Path.Combine(Folder(uncommitted,"T"),$"v00000003-{Guid.NewGuid():N}");
                chart=stem+".mgxc";journal=stem+".journal.json";
                using(var f=OpenFile(chart,FileMode.CreateNew,FileAccess.ReadWrite))d.SaveTo(f,d.View.Key);
                var format=new JsonSerializerOptions{
                    Converters={new System.Text.Json.Serialization.JsonStringEnumConverter<Variant>(allowIntegerValues:false)}
                };
                using(var f=OpenFile(journal,FileMode.CreateNew,FileAccess.Write)){
                    JsonSerializer.Serialize(f,d.History(),format);f.Flush(true);
                }
                logHash=Hash(journal);
                var replay=new Document(LabFiles.Source("T"));
                foreach(var entry in JsonSerializer.Deserialize<Entry[]>(Read(journal),format)!)replay.Replay(entry);
                Require(replay.View.Key.Hash==abandoned&&replay.View.Key.Revision==2,
                    "无标记候选的日志可独立回放到同一修订");
                Require(Hash(chart)==abandoned&&Count(uncommitted,"T")==2,"未发布候选具有有效谱面和日志，但没有提交标记");
            }
            using(var desk=new DeskStore(uncommitted)){
                var d=desk.Open("T");
                Require(d.View.Key.Hash==saved&&d.View.Key.Revision==1&&d.View.UndoCount==1&&!desk.HasUnsaved,
                    "重开忽略无标记的实物和历史");
                Add(d,5);desk.SaveAll();
                Require(d.View.Key.Hash!=abandoned&&Count(uncommitted,"T")==3,"新版本不复用未发布候选");
                saved=d.View.Key.Hash;
            }
            using(var desk=new DeskStore(uncommitted)){
                var d=desk.Open("T");
                Require(d.View.Key.Hash==saved&&d.View.Key.Revision==2&&Hash(chart)==abandoned&&Hash(journal)==logHash,
                    "重开按标记选择同代正确版本，同时保留未发布候选");
                orphans.Add(new{chart=Relative(chart),journal=Relative(journal),chartSHA256=abandoned,
                    journalSHA256=logHash,acceptedSHA256=saved});
            }
            foreach(var dir in Directory.EnumerateDirectories(root)){
                foreach(var track in Directory.EnumerateDirectories(dir,"track-*")){
                    string layout=Path.GetFileName(track)[6..];
                    Require(Hash(Path.Combine(track,"origin.mgxc"))==LabFiles.SeedHash(layout),
                        "起点摘要未变 "+Relative(track));
                }
            }
        }catch(Exception ex){Publish("FAIL",ex.Message);throw;}
        Publish("PASS");
    }
}
