"""Run a deterministic guest caller against both selected rand routes and OTP."""
from pathlib import Path
from tempfile import mkdtemp
from hashlib import sha256
from sys import argv
import json,os,subprocess

dotnet,otp,release=[Path(p).resolve(strict=True) for p in argv[1:]]
root=Path.cwd()
here=Path(__file__).resolve().parent
work=Path(mkdtemp(prefix="rand-guest-replay-",dir=root/"artifacts"))
print(work,flush=True)
env=dict(os.environ,DOTNET_ROOT=str(dotnet.parent),DOTNET_PROCESSOR_COUNT="2",TEMP=str(work),TMP=str(work))
for key in ("ERL_LIBS","ERL_FLAGS","ERL_AFLAGS","ERL_ZFLAGS","ERL_ROOTDIR","ERLANG_HOME"):
    env.pop(key,None)
env["ERL_FLAGS"]="+S 2:2 +A 2"
if (otp/"releases/29/OTP_VERSION").read_text().strip()!="29.2.1":
    raise SystemExit("Unexpected OTP version")
if subprocess.check_output([dotnet,"--version"],env=env).decode().strip()!="10.0.400":
    raise SystemExit("Unexpected SDK version")
def run(*cmd):
    subprocess.run(cmd,cwd=work,env=env,check=True,timeout=90)
def digest(path):
    return sha256(path.read_bytes()).hexdigest()
def check(name,expected):
    if digest(work/name)!=expected:
        raise SystemExit("Unexpected input "+name)
source=work/"rand_guest.erl"
source.write_bytes((here/source.name).read_bytes())
check(source.name,"d1df450da97082d4502cddcd8a6aaea42e61cd953ce9045ee35248a91c931b76")
run(otp/"bin/erlc.exe","+deterministic",source.name)
check("rand_guest.beam","f5309830acd017a0a574387e404b957b5d02c410e946848cc55e7f06a2df155b")
run(otp/"bin/erl.exe","-noshell","-eval",'R=rand_guest:run(),ok=file:write_file("rand_guest.etf",term_to_binary(R,[deterministic]),[exclusive]),halt().')
check("rand_guest.etf","614c4acb9aae433199d953021b012be223a5a1fba21c8bec6e740bf035eb0d01")
tests=root/"tests/Erlang.Tests"
stdlib=root/"src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp"
run(dotnet,"build",here/"Guest.csproj","-c","Release","-m:1","--artifacts-path",work/"build",
    "-p:UseSharedCompilation=false","-p:NuGetAudit=false",f"-p:ReleaseRoot={release}",f"-p:TestsRoot={tests}")
app=work/"build/bin/Guest/release/Guest.dll"
run(dotnet,"exec","--runtimeconfig",app.with_suffix(".runtimeconfig.json"),"--depsfile",
    release/"Erlang.Runtime.Bundle.deps.json",app,stdlib,release)
if not all((work/(mode+".etf")).read_bytes()==(work/"rand_guest.etf").read_bytes() for mode in ("Managed","Beam")):
    raise SystemExit("Guest replay disagrees")
report={name:digest(work/name) for name in [source.name,"rand_guest.beam","rand_guest.etf","Managed.etf","Beam.etf"]}
report.update({name:digest(release/name) for name in ["Erlang.Runtime.dll","Erlang.Otp.Stdlib.dll","Erlang.Runtime.Beam.dll"]})
(work/"guest.json").write_text(json.dumps(report,indent=2)+"\n",encoding="ascii")
