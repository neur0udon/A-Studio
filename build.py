"""Build the A Studio Windows x64 release from a clean checkout. Python 3.11+."""
import base64, hashlib, io, json, os, re, shutil, subprocess, sys, tempfile, urllib.request, zipfile
from pathlib import Path
from xml.etree import ElementTree as ET

if not __debug__:
    raise SystemExit("Run without -O.")
ROOT = Path(__file__).resolve().parent
SDK = os.environ.get("DOTNET_EXE") or shutil.which("dotnet")
CACHE = Path(os.environ.get("ASTUDIO_BUILD_CACHE", ROOT / ".cache")).resolve()
OUT = ROOT / "out"
RUNTIME = "microsoft.netcore.app.runtime.win-x64"
VERSION = "10.0.12"
PIN = "Oa/LIiAy6r6+LH+lGjfEkcaw9FZ5ateIhDGXG47vT2icruVFQmA5jOD/r+SRxWWJGzXnOvxnWFo+TEvemVcQ7g=="
RUN = "MVP-A-work/a-studio-04/runs/desk"
TOOLS = "Release/"+RUN+"/tools/"
NATIVE = {"libSkiaSharp.dll","libHarfBuzzSharp.dll","av_libglesv2.dll"}
EXE = "A Studio.exe"

def sha(data):
    return hashlib.sha256(data).hexdigest()

def encode(obj):
    return (json.dumps(obj,indent=2,ensure_ascii=False)+"\n").encode("utf-8")

def package(path):
    name=path.split("/")[-1]
    assert name.endswith(".nupkg") and re.fullmatch(r"[a-z0-9./-]+",path) and ".." not in path
    cached=CACHE/name
    local=Path.home()/".nuget"/"packages"/path
    if cached.is_file(): return cached.read_bytes()
    if local.is_file(): return local.read_bytes()
    with urllib.request.urlopen("https://api.nuget.org/v3-flatcontainer/"+path,timeout=90) as response:
        data=response.read()
    assert zipfile.is_zipfile(io.BytesIO(data)),name
    cached.write_bytes(data)
    return data

def dependencies():
    table=json.loads((ROOT/"dependencies.json").read_bytes())
    artifacts={}
    for path in sorted({row[0] for row in table.values()}):
        with zipfile.ZipFile(io.BytesIO(package(path))) as lib:
            for name,(pkg,relative,digest) in table.items():
                if pkg!=path: continue
                data=lib.read(relative)
                assert sha(data)==digest and name==Path(relative).name,name
                artifacts[name]=data
    assert artifacts.keys()==table.keys()
    return artifacts

def compile_all(work):
    files={}
    runtime_path=f"{RUNTIME}/{VERSION}/{RUNTIME}.{VERSION}.nupkg"
    blob=package(runtime_path)
    assert hashlib.sha512(blob).digest()==base64.b64decode(PIN)
    feed=work/"feed"
    feed.mkdir()
    (feed/Path(runtime_path).name).write_bytes(blob)
    with zipfile.ZipFile(io.BytesIO(blob)) as lib:
        for name in ["LICENSE.TXT","THIRD-PARTY-NOTICES.TXT"]:
            files["Release/licenses/DotNet-"+name]=lib.read(name)
    refs=dependencies()
    for name in NATIVE: files[TOOLS+name]=refs.pop(name)
    env=dict(os.environ,DOTNET_NOLOGO="1",DOTNET_CLI_TELEMETRY_OPTOUT="1",
             DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true",DOTNET_CLI_HOME=str(work/"cli"),
             NUGET_PACKAGES=str(work/"nuget"),DOTNET_GENERATE_ASPNET_CERTIFICATE="false")
    def compile_project(folder,project,vendor):
        root=work/folder
        src=root/"src"
        out=root/"app"
        shutil.copytree(ROOT/"src"/folder,src,ignore=shutil.ignore_patterns("obj","bin",".vs"))
        for name,data in vendor.items():
            f=src/("Refs" if project=="Desk" else "vendor")/name
            f.parent.mkdir(exist_ok=True)
            f.write_bytes(data)
        if project=="Desk":
            guard=src/"A04/Engine/LabFiles.cs"
            value=guard.read_bytes()
            for key in ["Chuni.Core","Chuni.Browse"]:
                token=("@"+key+"@").encode()
                assert value.count(token)==1
                value=value.replace(token,sha(vendor[key+".dll"]).encode())
            guard.write_bytes(value)
        config=src/"NuGet.Config"
        config.write_text('<configuration><packageSources><clear/><add key="pinned" value="../../feed"/></packageSources></configuration>',encoding="utf-8")
        subprocess.run([SDK,"build",src/(project+".csproj"),"--configfile",config,"-c","Release","-m:1",
                        "-p:UseSharedCompilation=false","-p:NuGetAudit=false","--disable-build-servers",
                        "-p:BaseIntermediateOutputPath="+str(root/"obj")+"/","-p:BaseOutputPath="+str(root/"bin")+"/",
                        "-p:PathMap="+str(root)+"=/_","-o",out,"-v:q"],env=env,cwd=root,check=True)
        return {p.name:p.read_bytes() for p in out.iterdir() if p.is_file()}
    refs["Chuni.Core.dll"]=compile_project("Chuni.Core","Chuni.Core",{})["Chuni.Core.dll"]
    refs["Chuni.Browse.dll"]=compile_project("Chuni.Browse","Chuni.Browse",{"Chuni.Core.dll":refs["Chuni.Core.dll"]})["Chuni.Browse.dll"]
    app=compile_project("Editor","Desk",refs)
    files[EXE]=app.pop(EXE)
    files.update({TOOLS+k:v for k,v in app.items()})
    return files

def source_list():
    return {p.relative_to(ROOT).as_posix():sha(p.read_bytes()) for p in sorted((ROOT/"src").rglob("*"))
            if p.is_file() and p.suffix in {".cs",".csproj",".props",".mgxc",".ttf",".txt"}
            and not set(p.relative_to(ROOT).parts)&{"bin","obj"}}

def assemble(work):
    project=ET.parse(ROOT/"src/Editor/Desk.csproj")
    release=project.findtext(".//InformationalVersion")
    version=project.findtext(".//AssemblyVersion")
    assert version==project.findtext(".//FileVersion") and re.fullmatch(r"R\d+\.\d+(?:\.\d+)?(?:\.fix\d+)?",release)
    name="A110-"+release+"-Clean"
    filename=name+"-win-x64.zip"
    files=compile_all(work)
    files["readme.txt"]=b"\xef\xbb\xbf"+(ROOT/"readme.txt").read_text(encoding="utf-8-sig").replace("\n","\r\n").encode()
    for src in (ROOT/"licenses").iterdir():
        assert src.is_file() and not src.is_symlink()
        files["Release/licenses/"+src.name]=src.read_bytes()
    files["Release/licenses/NotoSans-OFL.txt"]=(ROOT/"src/Editor/Desk/Fonts/OFL.txt").read_bytes()
    files["Release/licenses/GPL-3.0.txt"]=(ROOT/"LICENSE").read_bytes()
    meta=dict(name=name,revision=release,assembly="AStudio.Desk",runRoot=RUN,verdict="PASS",smoke=False,
              production="LOCKED",formalCells=0,merge=False,phaseB=False,
              tools={k[len(TOOLS):]:sha(v) for k,v in sorted(files.items()) if k.startswith(TOOLS)},
              sources=source_list(),runtime=VERSION,selfContained=True,packagerSHA256=sha(Path(__file__).read_bytes()),
              launcherSHA256=sha(files[EXE]),readmeSHA256=sha(files["readme.txt"]))
    files["Release/build.json"]=encode(meta)
    files["Release/SHA256SUMS.txt"]="".join(sha(files[k])+"  "+k[8:]+"\n" for k in sorted(files) if k.startswith("Release/")).encode()
    assert len({k.casefold() for k in files})==len(files)
    clean=work/"host"
    package_bytes=io.BytesIO()
    with zipfile.ZipFile(package_bytes,"w") as z:
        for k,v in sorted(files.items()):
            assert k in (EXE,"readme.txt","Release/build.json","Release/SHA256SUMS.txt") or k.startswith((TOOLS,"Release/licenses/"))
            assert not k.endswith((".pdb",".astudio",".mgxc",".wav",".mp3",".log"))
            for enc in ("utf-8","utf-16-le"):
                assert str(Path.home()).lower().encode(enc) not in v.lower(),k
            part=zipfile.ZipInfo(k,(2026,12,30,0,0,0))
            part.create_system=0
            part.external_attr=32
            z.writestr(part,v,compress_type=zipfile.ZIP_DEFLATED,compresslevel=6)
            path=clean/k
            path.parent.mkdir(parents=True,exist_ok=True)
            path.write_bytes(v)
    subprocess.run([clean/EXE,"--verify-host"],cwd=work,env=dict(os.environ,ASTUDIO_AUDIO_SILENT="1",
                   DOTNET_DISABLE_GUI_ERRORS="1",DOTNET_MULTILEVEL_LOOKUP="0"),timeout=60,check=True)
    assert not any((clean/"Release"/RUN/"data").iterdir())
    data=package_bytes.getvalue()
    manifest=dict(schema=1,product="A Studio",edition=110,platform="win-x64",version=version,
                  displayVersion=release,package=filename,size=len(data),sha256=sha(data))
    return manifest,data

def main():
    if os.name!="nt" or not SDK: raise SystemExit("Use a Windows x64 machine with .NET 10 SDK on PATH.")
    CACHE.mkdir(exist_ok=True,parents=True)
    with tempfile.TemporaryDirectory(prefix="astudio-") as location:
        manifest,data=assemble(Path(location))
    OUT.mkdir(exist_ok=True)
    archive=OUT/manifest["package"]
    if archive.exists() and sha(archive.read_bytes())!=manifest["sha256"]:
        raise SystemExit("This version already has different bytes. Bump the version or move the old archive.")
    if not archive.exists():
        with archive.open("xb") as f: f.write(data)
    assert sha(archive.read_bytes())==manifest["sha256"]
    index=OUT/"latest.json"
    tmp=index.with_suffix(".tmp")
    tmp.write_bytes(encode(manifest))
    tmp.replace(index)
    print(json.dumps(manifest))

if __name__=="__main__": main()
