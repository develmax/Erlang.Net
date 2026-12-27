"""Rebuild OTP observations and replay against a linked Release or a stripped source build."""
from hashlib import sha256
from os import environ
from pathlib import Path
from sys import argv
from tempfile import mkdtemp
import json
import subprocess

import host
import suite

if len(argv) != 6 or argv[1] not in {"linked","pure","whole","groups"}:
    raise SystemExit("run.py linked|whole|groups DOTNET OTP_ROOT RELEASE OTP_GIT\nrun.py pure DOTNET OTP_ROOT NO_ORIGINAL_TARGETS SOURCE_ROOT")
mode = argv[1]
dotnet, otp, first, second = [Path(value).resolve(strict=True) for value in argv[2:]]
root = Path.cwd()
here = Path(__file__).resolve().parent
tests = root / "tests/Erlang.Tests"
tools = root / "tools/Validation/Erlang.FilelibCompatibility"
stdlib = root / "src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp"
if (otp / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
if subprocess.check_output([dotnet, "--version"]).decode().strip() != "10.0.400":
    raise SystemExit("Expected SDK 10.0.400")
(root / "artifacts").mkdir(exist_ok=True)
work = Path(mkdtemp(prefix="filelib-" + mode + "-",dir=root / "artifacts"))
print(work, flush=True)
env = dict(environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="2",
           DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
for key in ("ERL_LIBS","ERL_FLAGS","ERL_AFLAGS","ERL_ZFLAGS","ERL_ROOTDIR","ERLANG_HOME","WSLENV"):
    env.pop(key,None)
env["TEMP"] = env["TMP"] = str(work)

def run(*args, cwd=work, environment=env):
    subprocess.run(args,cwd=cwd,env=environment,check=True,timeout=720)

def build(name, *properties):
    run(dotnet,"build",here / (name + ".csproj"),"-m:1","-c","Release",
        "--artifacts-path",work / "build","-p:UseSharedCompilation=false","-p:NuGetAudit=false",
        f"-p:TestsRoot={tests}",*properties)
    return work / "build/bin" / name / "release" / (name + ".dll")

def linked(project,*args,cwd=work,environment=env):
    run(dotnet,"exec","--runtimeconfig",project.with_suffix(".runtimeconfig.json"),
        "--depsfile",first / "Erlang.Runtime.Bundle.deps.json",project,*args,cwd=cwd,environment=environment)

def digest(path):
    return sha256(path.read_bytes()).hexdigest()

def match(expected,actual):
    if expected.read_bytes() != actual.read_bytes():
        raise SystemExit(f"Different bytes in {actual.name}")
    return {"bytes":actual.stat().st_size,"sha256":digest(actual)}

def git_file(name):
    return subprocess.check_output(["git","-C",second,"show",f"{commit}:{name}"])

record = {"mode":mode,"inputs":{},"fixtures":{},"routes":{}}
if mode != "pure":
    commit = "6c3c93a67d57d665c2fe204fcf587cb22eaf328f"
    if subprocess.check_output(["git","-C",second,"rev-parse","OTP-29.2.1^{commit}"]).decode().strip() != commit:
        raise SystemExit("Different OTP source tag")
    record["commit"] = commit
    sources = ["lib/stdlib/src/filelib.erl","lib/stdlib/test/filelib_SUITE.erl","lib/kernel/src/file_server.erl",
               "lib/kernel/src/file.erl","erts/preloaded/src/prim_file.erl","erts/preloaded/src/erl_prim_loader.erl",
               "lib/stdlib/src/re.erl","erts/emulator/nifs/win32/win_prim_file.c","erts/emulator/nifs/unix/unix_prim_file.c"]
    record["sources"] = {name:sha256(git_file(name)).hexdigest() for name in sources}
    if git_file(sources[0]) != (stdlib / "filelib.erl").read_bytes():
        raise SystemExit("Different retained source")
    record["images"] = {}
    for name in ["filelib","rand","filename","lists","sets","ordsets","gb_sets","re"]:
        reference, = otp.glob(f"lib/stdlib-*/ebin/{name}.beam")
        image = stdlib / (name + ".beam")
        record["images"][image.name] = match(reference,image)["sha256"]
    inputs = ["Erlang.Runtime.dll","Erlang.Runtime.Beam.dll","Erlang.Otp.Stdlib.dll",
              "Erlang.Otp.Kernel.dll","Erlang.Terms.dll","Erlang.Serialization.dll",
              "Erlang.Beam.Format.dll","Erlang.Runtime.Bundle.deps.json"]
    record["inputs"] = {name:digest(first/name) for name in inputs}
    if mode == "linked":
        replay = build("Replay",f"-p:ReleaseRoot={first}")
    official = build("Suite",f"-p:ReleaseRoot={first}")
    suites = work / "suite"
    suites.mkdir()
    suite.prepare(otp,suites,git_file(sources[1]),env,mode)
    record["images"]["filelib_SUITE.beam"] = digest(suites/"filelib_SUITE.beam")
    if mode == "groups":
        record["images"]["filelib_groups.beam"] = digest(suites/"filelib_groups.beam")
        record["sources"]["filelib_groups.erl"] = digest(suites/"filelib_groups.erl")
    record["fixtures"]["suite"] = digest(suites/"suite.etf")
    location = work
else:
    record["targets"] = digest(first)
    if record["targets"] != "25f09a1b31bd2327b3058098e1a43c34e871256e8049894a12858926ddf6ff0c":
        raise SystemExit("Unexpected NoOriginal.targets")
    if (second/"src/Otp/Original").exists() or (second/"src/Runtime/Erlang.Runtime.Beam").exists() or any(second.rglob("*.beam")):
        raise SystemExit("Source root still contains original projects, engines or images")
    replay = build("Replay",f"-p:RepositoryRoot={second}",f"-p:CustomAfterMicrosoftCommonTargets={first}")
    # The live input trees are outside the inspected managed binary directory.
    location = work
    record["inputs"] = {p.name:digest(p) for p in sorted(replay.parent.glob("Erlang.*.dll"))}

def suites_only():
    failures = []
    for route in ("Managed","Beam"):
        try:
            linked(official,first,stdlib,route,mode,cwd=suites)
            result = record["routes"].setdefault(route,{})
            result["suite"] = match(suites/"suite.etf",suites/f"{route}-suite.etf")
            result["official" if mode != "groups" else "supplemental"] = json.loads((suites/f"{route}-suite.json").read_text(encoding="ascii"))
        except subprocess.CalledProcessError as error:
            record["routes"].setdefault(route,{})["failure"] = error.returncode
            failures.append(route)
        (work/(mode+".json")).write_text(json.dumps(record,indent=2)+"\n",encoding="ascii")
    if failures:
        raise SystemExit("Failed suite processes "+", ".join(failures))
    checks = "supplemental" if mode == "groups" else "official"
    for key in ("cases","requests","fixtureBytes","writeSha256"):
        if record["routes"]["Managed"][checks][key] != record["routes"]["Beam"][checks][key]:
            raise RuntimeError(f"Different fixture effects in {key}")

if mode in {"whole","groups"}:
    suites_only()
    raise SystemExit(0)

run(otp/"bin/escript.exe",tools/"capture.escript",location/"filelib_contract.etf",cwd=location)
record["fixtures"]["contract"] = match(tests/"Resources/Beam/filelib_contract.etf",location/"filelib_contract.etf")
record["host"] = host.prepare(otp,location,env)
record["sdk"] = "10.0.400"
record["otp"] = "29.2.1"
record["oracle"] = {name:digest(otp/"bin"/name) for name in ("escript.exe","erl.exe","erlc.exe")}
record["fixtures"]["host"] = digest(location/"host.etf")
for route in (("Managed","Beam") if mode=="linked" else ("Pure",)):
    folder = host.route(location,route)
    if mode=="linked":
        linked(replay,route,first,stdlib/"filelib.beam",cwd=folder)
    else:
        run(dotnet,replay,route,cwd=folder,environment=dict(env,PATH=""))
    result = {name:match(location/(name+".etf"),location/f"{route}-{name}.etf") for name in ("filelib_contract","host")}
    result["effects"] = host.verify(folder)
    result["live"] = json.loads((location/f"{route}-host.json").read_text(encoding="ascii"))
    record["routes"][route] = result
    (work/(mode+".json")).write_text(json.dumps(record,indent=2)+"\n",encoding="ascii")
if mode == "linked":
    suites_only()
