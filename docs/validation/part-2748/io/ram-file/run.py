"""Compare OTP 29.2.1 with the linked Release or physically stripped managed projects."""
from hashlib import sha256
from os import environ
from pathlib import Path
from sys import argv
from tempfile import mkdtemp
import json
import subprocess

if len(argv) != 6 or argv[1] not in {"linked", "pure"}:
    raise SystemExit("run.py linked DOTNET OTP_ROOT RELEASE OTP_GIT\nrun.py pure DOTNET OTP_ROOT NO_ORIGINAL_TARGETS SOURCE_ROOT")
mode = argv[1]
dotnet, otp, first, second = [Path(value).resolve(strict=True) for value in argv[2:]]
root = Path.cwd()
here = Path(__file__).resolve().parent
tests = root / "tests/Erlang.Tests"
tools = root / "tools/Validation/Erlang.RamFileCompatibility"
foundation = root / "src/Otp/Original/Foundation"
stdlib = foundation / "Erlang.Otp.Stdlib.Beam/Otp"
kernel = foundation / "Erlang.Otp.Kernel.Beam/Otp"
erts = foundation / "Erlang.Otp.Erts.Beam/Otp"
if (otp / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
(root / "artifacts").mkdir(exist_ok=True)
work = Path(mkdtemp(prefix="ram-file-" + mode + "-", dir=root / "artifacts"))
print(work, flush=True)
env = dict(environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="2",
           DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", TEMP=str(work), TMP=str(work))
env["ERL_CRASH_DUMP"] = str(work / "crash.log")
for key in ("ERL_LIBS","ERL_FLAGS","ERL_AFLAGS","ERL_ZFLAGS","ERL_ROOTDIR","ERLANG_HOME","WSLENV"):
    env.pop(key, None)
if subprocess.check_output([dotnet, "--version"], env=env).decode().strip() != "10.0.400":
    raise SystemExit("Expected SDK 10.0.400")


def run(*args, cwd=work, environment=env):
    subprocess.run(args, cwd=cwd, env=environment, check=True, timeout=720)


def build(name, *properties):
    run(dotnet, "build", here / (name + ".csproj"), "-m:1", "-c", "Release",
        "--artifacts-path", work / "build", "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
        f"-p:TestsRoot={tests}", *properties)
    return work / "build/bin" / name / "release" / (name + ".dll")


def linked(project, *args, cwd):
    run(dotnet, "exec", "--runtimeconfig", project.with_suffix(".runtimeconfig.json"),
        "--depsfile", first / "Erlang.Runtime.Bundle.deps.json", project, *args, cwd=cwd)


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def match(expected, actual):
    if expected.read_bytes() != actual.read_bytes():
        raise SystemExit(f"Different bytes in {actual.name}")
    return {"bytes": actual.stat().st_size, "sha256": digest(actual)}


def git_file(name):
    return subprocess.check_output(["git", "-C", second, "show", f"{commit}:{name}"], env=env)


def folder(name):
    path = work / name
    path.mkdir()
    return path


def save():
    (work / (mode + ".json")).write_text(json.dumps(record, indent=2) + "\n", encoding="ascii")


def oracle(script, *args, cwd):
    run(otp / "bin/escript.exe", script, *args, cwd=cwd)


record = {"mode": mode, "otp": "29.2.1", "sdk": "10.0.400",
          "oracle": {name: digest(otp / "bin" / name) for name in ("escript.exe", "erl.exe", "erlc.exe")},
          "inputs": {}, "fixtures": {}, "routes": {}}
expected_oracle = {
    "escript.exe": "076590541b3930133e32068d8d1700ababb52b3ffaeaa206a4c4d388a79afddf",
    "erl.exe": "3297e71a7f56a434c8aaf0ebe0d9ff0999628c853b5dcedfe5e283bfb0279798",
    "erlc.exe": "9fbe9f7fe94654665ae3b20dc3108d7a0e91e40ee0cfb6b35459b89929232d4d"
}
if record["oracle"] != expected_oracle:
    raise SystemExit("Expected the pinned OTP 29.2.1 executables")
if mode != "pure":
    commit = "6c3c93a67d57d665c2fe204fcf587cb22eaf328f"
    if subprocess.check_output(["git", "-C", second, "rev-parse", "OTP-29.2.1^{commit}"], env=env).decode().strip() != commit:
        raise SystemExit("Different OTP source tag")
    record["commit"] = commit
    record["sources"] = {}
    record["images"] = {}
    for app,directory,prefix,modules in [
        ("stdlib",stdlib,"lib/stdlib/src",["io","lists","proplists","filename"]),
        ("kernel",kernel/"src","lib/kernel/src",["ram_file","file","file_server","file_io_server","raw_file_io","raw_file_io_list"]),
        ("erts",erts/"src","erts/preloaded/src",["prim_file","prim_buffer"]),
    ]:
        for module in modules:
            path = prefix + "/" + module + ".erl"
            original = git_file(path)
            src = directory / (module + ".erl")
            if original.replace(b"\r\n",b"\n") != src.read_bytes().replace(b"\r\n",b"\n"):
                raise SystemExit(f"Different retained source {path}")
            record["sources"][path] = {"git":sha256(original).hexdigest(),"retained":digest(src)}
            if module in {"file","io","ram_file","raw_file_io","raw_file_io_list"}:
                trusted, = otp.glob(f"lib/{app}-*/ebin/{module}.beam")
                image = (stdlib if app == "stdlib" else kernel / "ebin") / trusted.name
                record["images"][image.name] = match(trusted,image)["sha256"]
    driver = "erts/emulator/drivers/common/ram_file_drv.c"
    record["sources"][driver] = sha256(git_file(driver)).hexdigest()
    if record["sources"][driver] != "215cb7b6ac879e188fa07f886d4005cdafd169d6920893e1e5a789b243408e58":
        raise SystemExit("Different OTP driver")
    if record["images"]["ram_file.beam"] != "3edfd3fbbffc0c41bce1115ba584234525158266dcc70f8c9ca97b75613bc351":
        raise SystemExit("Different RAM image")
    inputs = ["Erlang.Runtime.dll", "Erlang.Runtime.Beam.dll", "Erlang.Otp.Stdlib.dll",
              "Erlang.Otp.Kernel.dll", "Erlang.Terms.dll", "Erlang.Serialization.dll",
              "Erlang.Beam.Format.dll", "Erlang.Runtime.Bundle.deps.json"]
    record["inputs"] = {name: digest(first / name) for name in inputs}
    replay = build("Replay", f"-p:ReleaseRoot={first}")
else:
    record["targets"] = digest(first)
    if record["targets"] != "25f09a1b31bd2327b3058098e1a43c34e871256e8049894a12858926ddf6ff0c":
        raise SystemExit("Unexpected NoOriginal.targets")
    if (second / "src/Otp/Original").exists() or (second / "src/Runtime/Erlang.Runtime.Beam").exists() or any(second.rglob("*.beam")):
        raise SystemExit("Source root still contains original projects, engines or images")
    replay = build("Replay", f"-p:RepositoryRoot={second}", f"-p:CustomAfterMicrosoftCommonTargets={first}")
    record["inputs"] = {p.name: digest(p) for p in sorted(replay.parent.glob("Erlang.*.dll"))}
    if set(record["inputs"]) != {"Erlang.Runtime.dll", "Erlang.Otp.Stdlib.dll", "Erlang.Otp.Kernel.dll",
                                "Erlang.Terms.dll", "Erlang.Serialization.dll", "Erlang.Beam.Format.dll"}:
        raise SystemExit("Unexpected set of projects in the stripped build")

expected = {}
for name,script in [("contract","capture"),("lifetime","lifetime")]:
    filename = "ram_file_" + name + ".etf"
    where = folder("otp-" + name)
    oracle(tools/(script+".escript"),cwd=where)
    expected[name] = where/filename
    record["fixtures"][name] = match(tests/"Resources/Beam"/filename,expected[name])
save()
failures=[]
for route in (("Managed","Beam") if mode=="linked" else ("Pure",)):
    where=folder(route)
    row=record["routes"].setdefault(route,{})
    try:
        if mode=="linked":
            linked(replay,route,expected["contract"],first,kernel/"ebin",expected["lifetime"],cwd=where)
        else:
            run(dotnet,replay,route,expected["contract"],"-","-",expected["lifetime"],cwd=where,environment=dict(env,PATH=""))
        row["contract"]=match(expected["contract"],where/(route+".etf"))
        row["lifetime"]=match(expected["lifetime"],where/(route+"-lifetime.etf"))
    except subprocess.CalledProcessError as error:
        failures.append(route)
        row["failure"]=error.returncode
    save()

if mode=="linked":
    suite=folder("suite")
    source="lib/kernel/test/ram_file_SUITE.erl"
    retained=suite/"ram_file_SUITE.erl"
    retained.write_bytes(git_file(source))
    record["sources"][source]=digest(retained)
    if digest(retained)!="b025bd753363ce90b91d43dd256cb346bea2450bb63608a7518ffa5a6b383c72":
        raise SystemExit("Different OTP suite")
    run(otp/"bin/erlc.exe","+deterministic","ram_file_SUITE.erl",cwd=suite,environment=dict(env,ERL_FLAGS="+S 2:2 +A 2"))
    record["images"]["ram_file_SUITE.beam"]=digest(suite/"ram_file_SUITE.beam")
    oracle(here/"suite.escript",suite,work/"suite.etf",cwd=folder("otp-suite"))
    record["fixtures"]["suite"]=digest(work/"suite.etf")
    save()
    official=build("Suite",f"-p:ReleaseRoot={first}")
    for scope in ("ordinary","sparse"):
        for route in ("Managed","Beam"):
            row=record["routes"][route]
            output=work/(route+"-"+scope+".etf")
            try:
                linked(official,route,first,stdlib,kernel/"ebin",suite,output,scope,cwd=folder(route+"-"+scope))
                if scope=="ordinary":
                    row["suite"]=match(work/"suite.etf",output)
                else:
                    row["sparse"]={"bytes":output.stat().st_size,"sha256":digest(output)}
            except subprocess.CalledProcessError as error:
                row[scope+"Failure"]=error.returncode
                failures.append(route+"-"+scope)
            save()
    if not failures:
        record["matchedSparseDotnetOnly"]=match(work/"Managed-sparse.etf",work/"Beam-sparse.etf")
        save()
if failures:
    raise SystemExit("Failed replay processes "+", ".join(failures))
print("Passed",mode,"RAM contracts")
