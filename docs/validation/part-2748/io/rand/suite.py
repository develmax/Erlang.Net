"""Direct, unedited non-cryptographic rand_SUITE callbacks with an optional separate helper diagnostic."""
from pathlib import Path
from hashlib import sha256
from sys import argv
from tempfile import mkdtemp
import json,os,subprocess,time

dotnet,otp,release,git=[Path(p).resolve(strict=True) for p in argv[1:5]]
name=argv[5]
split=name=="api_eq_1"
if name not in ("uniform_real_conv","api_eq","api_eq_1","exsp_jump_api"):
    raise SystemExit("Unknown callback")
root=Path.cwd()
here=Path(__file__).resolve().parent
tests=root/"tests/Erlang.Tests"
stdlib=root/"src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp"
work=Path(mkdtemp(prefix="rand-suite-"+name+"-",dir=root/"artifacts"))
print(work,flush=True)
env=dict(os.environ,DOTNET_ROOT=str(dotnet.parent),DOTNET_PROCESSOR_COUNT="2",TEMP=str(work),TMP=str(work),
         DOTNET_CLI_TELEMETRY_OPTOUT="1",DOTNET_NOLOGO="1")
for key in ("ERL_LIBS","ERL_FLAGS","ERL_AFLAGS","ERL_ZFLAGS","ERL_ROOTDIR","ERLANG_HOME","WSLENV"):
    env.pop(key,None)
env["ERL_FLAGS"]="+S 2:2 +A 2"
commit="6c3c93a67d57d665c2fe204fcf587cb22eaf328f"
def digest(path): return sha256(path.read_bytes()).hexdigest()
def run(*cmd,timeout=120):
    subprocess.run(cmd,cwd=work,env=env,check=True,timeout=timeout)

if (otp/"releases/29/OTP_VERSION").read_text().strip()!="29.2.1":
    raise SystemExit("Wrong release")
if subprocess.check_output([dotnet,"--version"],env=env).decode().strip()!="10.0.400":
    raise SystemExit("Wrong SDK")
if subprocess.check_output(["git","-C",git,"rev-parse","OTP-29.2.1^{commit}"],env=env).decode().strip()!=commit:
    raise SystemExit("Wrong OTP source")
src=work/"rand_SUITE.erl"
src.write_bytes(subprocess.check_output(["git","-C",git,"show",commit+":lib/stdlib/test/rand_SUITE.erl"],env=env))
if digest(src)!="52a624c4ad538a0f91e75d80ed3d8cb1ebb87e45a59f93bd781d91d4e75c63ce":
    raise SystemExit("Wrong suite source")
flags=["+deterministic"]+(["+export_all"] if split else [])
run(otp/"bin/erlc.exe",*flags,src.name)
image=work/"rand_SUITE.beam"
if digest(image)!=("590e273d5b5946458685820294b01ba5660ef63407777dedcec5c2becd931873" if split else "7dd5039725a8e15f23fb05ebffe3e55095a591364ed653cf434cb6ba12821ead"):
    raise SystemExit("Different suite image")
algs=["default","exsss","exrop","exsp","exs1024s","exs64","exsplus","exs1024","exro928ss"] if split else [""]
run(dotnet,"build",here/"Suite.csproj","-m:1","-c","Release","--artifacts-path",work/"build",
   "-p:UseSharedCompilation=false","-p:NuGetAudit=false",f"-p:TestsRoot={tests}",f"-p:ReleaseRoot={release}")
app=work/"build/bin/Suite/release/Suite.dll"
receipt={"name":name,"flags":flags,"source":digest(src),"suite":digest(image),"deadline":180,
    "runtime":digest(release/"Erlang.Runtime.dll"),"stdlib":digest(release/"Erlang.Otp.Stdlib.dll"),
    "cases":[]}
def save():
    (work/"report.json").write_text(json.dumps(receipt,indent=2)+"\n",encoding="ascii")
for alg in algs:
    parameter="rand:seed("+alg+",{1,2,3})" if split else "[]"
    expression='{module,rand_SUITE}=code:load_abs(filename:absname("rand_SUITE")),ok=rand_SUITE:'+name+"("+parameter+"),halt()."
    run(otp/"bin/erl.exe","-noshell","-eval",expression,timeout=180)
    for mode in ("Managed","Beam"):
        case={"route":mode,"algorithm":alg or None,"otp":"ok"}
        receipt["cases"].append(case)
        log=work/(mode+alg+".log")
        print(mode,name,alg,flush=True)
        started=time.monotonic()
        try:
            with log.open("wb") as output:
                result=subprocess.run([dotnet,"exec","--runtimeconfig",app.with_suffix(".runtimeconfig.json"),
                    "--depsfile",release/"Erlang.Runtime.Bundle.deps.json",app,mode,stdlib,name,image,alg],
                    cwd=work,env=env,timeout=210,stdout=output,stderr=subprocess.STDOUT)
            case["exitCode"]=result.returncode
        except subprocess.TimeoutExpired:
            case["hostTimeout"]=True
        case["elapsedMs"]=round((time.monotonic()-started)*1000)
        case["log"]=log.read_text(encoding="utf-8",errors="replace").splitlines()
        print(case,flush=True)
        save()
if not all(case.get("exitCode")==0 for case in receipt["cases"]):
    raise SystemExit("One or more callbacks failed")
