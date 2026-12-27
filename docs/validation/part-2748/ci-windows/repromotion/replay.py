"""Replay isolated ownership checks on one controller and two runtime directories."""
from pathlib import Path
import argparse
import ctypes
import hashlib
import json
import os
import shutil
import subprocess
import tempfile

HERE=Path(__file__).resolve().parent
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()
def validate(label,directory,baseline,code,log):
    lines=log.read_text(encoding="utf-8-sig").splitlines()
    raw=[json.loads(s)for s in lines if s.startswith("{")]
    if label=="fault":
        assert len(raw)==4
        assert {(d["shared"],d["binary"])for d in raw}=={(a,b)for a in (False,True) for b in (False,True)}
        assert all(row["forced"] and row["same"] and "AddSlab" in row["trace"] for row in raw)
        assert all(row["stale"]==int(baseline) for row in raw)
        assert lines[-1]=="Remaining spans 0 old 0"
        failed=sum(row["stale"] for row in raw)
        total=4
    else:
        calls=["HibernateInPlace","HibernateUntilMessage"] if label=="actual" else [None]
        total=8*len(calls)
        failed=0
        for call in calls:
            for pooled in (False,True):
                for count in (3,4,5,6):
                    match=[d for d in raw if d.get("call")==call and d["shared"]==pooled and d["retained"]==count]
                    phases={row["where"]:row for row in match if "where"in row}
                    assert len(phases)==sum("where"in row for row in match)
                    assert phases["promoted"]["capacity"]==271 and phases["promoted"]["young"]==233
                    if label=="probe":
                        assert phases["swept"]["young"]==271
                    expected=count*2+5
                    sleep=phases["asleep"]
                    assert sleep["capacity"]==sleep["young"]==expected
                    assert {"kind":"old_heap" if baseline else "heap","bytes":expected*8} in sleep["spans"]
                    errors=[row for row in match if "error"in row]
                    if baseline and count in (4,5):
                        assert len(errors)==1 and "NativeAllocationArena.Shrink" in errors[0]["StackTrace"]
                        assert errors[0]["error"]=="InvalidOperationException"
                        assert "resumed" not in phases
                        failed+=1
                    else:
                        assert not errors and "cleared" in phases
                        if count in (4,5):
                            resumed=phases["resumed"]
                            assert resumed["capacity"]==245 and resumed["young"]==233
                            assert {"kind":"old_heap","bytes":96} in resumed["spans"]
    assert code==failed,(label,code,failed)
    return dict(raw=sha(log),controller=sha(directory/"Probe.dll"),assemblies={p.name:sha(p)for p in sorted(directory.glob("Erlang.*.dll"))},
                passed=total-failed,failed=failed,total=total)
def pair(label,base,fixed):
    assert base["controller"]==fixed["controller"]
    diff={key for key,value in fixed["assemblies"].items()if base["assemblies"][key]!=value}
    assert diff=={"Erlang.Runtime.dll"}
    print(label,base["passed"],"/",base["total"],"->",fixed["passed"],"/",fixed["total"],flush=True)
    return dict(baseline=base,candidate=fixed)
def free_memory():
    if os.name=="nt":
        buf=ctypes.create_string_buffer(64)
        ctypes.c_uint32.from_buffer(buf).value=64
        if not ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(buf)):raise RuntimeError("memory status")
        if ctypes.c_uint64.from_buffer(buf,16).value < 6*1024**3:raise RuntimeError("Need 6 GiB free")
def replay():
    if not __debug__:raise SystemExit("Run without -O")
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("dotnet",type=Path)
    p.add_argument("baseline",type=Path)
    p.add_argument("candidate",type=Path)
    p.add_argument("--output",type=Path,default=HERE)
    a=p.parse_args()
    dotnet=a.dotnet.resolve(strict=True)
    old=a.baseline.resolve(strict=True)
    new=a.candidate.resolve(strict=True)
    result=Path(tempfile.mkdtemp(prefix="replay-",dir=a.output.resolve(strict=True)))
    print("Evidence",result,flush=True)
    env=dict(os.environ,DOTNET_ROOT=str(dotnet.parent),DOTNET_PROCESSOR_COUNT="1",TEMP=str(result),TMP=str(result),
        DOTNET_CLI_HOME=str(result/"home"),NUGET_PACKAGES=str(result/"packages"),DOTNET_NOLOGO="1",
        DOTNET_CLI_TELEMETRY_OPTOUT="1",DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true")
    report={}
    for label in ("probe","actual","fault"):
        free_memory()
        source=result/label
        source.mkdir()
        for filename in ("Program.cs","Probe.csproj"):shutil.copyfile(HERE/label/filename,source/filename)
        with (source/"build.log").open("wb")as stdout:
            subprocess.run([dotnet,"build",source/"Probe.csproj","-m:1","-c","Release","--configfile",HERE/"NuGet.Config",
                "--artifacts-path",source/"build","-p:NuGetAudit=false","-p:BuildInParallel=false","-p:UseSharedCompilation=false",
                f"-p:RuntimeAssemblies={old}"],cwd=source,env=env,stdin=subprocess.DEVNULL,stdout=stdout,stderr=subprocess.STDOUT,
                check=True,timeout=120)
        # Compare matched distributions as well as one isolated runtime change.
        # Both isolated cases need the new Terms accessor used by the registry.
        records = {}
        for name in ("published", "baseline", "candidate", "release"):
            free_memory()
            target = source / name
            shutil.copytree(source / "build/bin/Probe/release", target)
            for lib in target.glob("Erlang.*.dll"):
                replace = (name == "release"
                           or (name in ("baseline", "candidate") and lib.name == "Erlang.Terms.dll")
                           or (name == "candidate" and lib.name == "Erlang.Runtime.dll"))
                reference = (new if replace else old) / lib.name
                if replace:
                    shutil.copy2(reference, lib)
                assert sha(lib) == sha(reference)
            log = source / (name + ".log")
            with log.open("wb") as stdout:
                proc = subprocess.run([dotnet, target / "Probe.dll"], cwd=target, env=dict(env, PATH=""),
                                      stdin=subprocess.DEVNULL, stdout=stdout, stderr=subprocess.STDOUT, timeout=90)
            records[name] = validate(label, target, name in ("published", "baseline"), proc.returncode, log)
        row = pair(label, records["baseline"], records["candidate"])
        row.update(published=records["published"], release=records["release"])
        assert len({r["controller"] for r in row.values()}) == 1
        assert row["published"]["failed"] == row["baseline"]["failed"]
        assert row["candidate"]["passed"] == row["release"]["passed"]
        row["source"]=sha(source/"Program.cs")
        row["project"]=sha(source/"Probe.csproj")
        report[label]=row
        (result/"comparison.json").write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8",newline="\n")
if __name__=="__main__":replay()
