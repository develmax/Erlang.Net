"""Compare OTP 29.2.1 with the linked Release or physically stripped managed projects."""
from hashlib import sha256
from os import environ
from pathlib import Path
from sys import argv
from tempfile import mkdtemp
import json
import subprocess

if len(argv) != 6 or argv[1] not in {"linked", "pure", "all"}:
    raise SystemExit("run.py [linked|all] DOTNET OTP_ROOT RELEASE OTP_GIT\nrun.py pure DOTNET OTP_ROOT NO_ORIGINAL_TARGETS SOURCE_ROOT")
full = argv[1] == "all"
mode = "linked" if full else argv[1]
dotnet, otp, first, second = [Path(value).resolve(strict=True) for value in argv[2:]]
root = Path.cwd()
here = Path(__file__).resolve().parent
tests = root / "tests/Erlang.Tests"
tools = root / "tools/Validation/Erlang.ZlibCompatibility"
foundation = root / "src/Otp/Original/Foundation"
stdlib = foundation / "Erlang.Otp.Stdlib.Beam/Otp"
kernel = foundation / "Erlang.Otp.Kernel.Beam/Otp"
erts = foundation / "Erlang.Otp.Erts.Beam/Otp"
if (otp / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
(root / "artifacts").mkdir(exist_ok=True)
work = Path(mkdtemp(prefix="zlib-" + argv[1] + "-", dir=root / "artifacts"))
print(work, flush=True)
env = dict(environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="2",
           DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", TEMP=str(work), TMP=str(work))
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
if mode != "pure":
    commit = "6c3c93a67d57d665c2fe204fcf587cb22eaf328f"
    if subprocess.check_output(["git", "-C", second, "rev-parse", "OTP-29.2.1^{commit}"], env=env).decode().strip() != commit:
        raise SystemExit("Different OTP source tag")
    record["commit"] = commit
    record["sources"] = {}
    record["images"] = {}
    for module, filename in [("zlib", "erts/preloaded/src/zlib.erl")]:
        src = erts / "src" / (module + ".erl")
        if git_file(filename) != src.read_bytes():
            raise SystemExit(f"Different retained source {filename}")
        record["sources"][filename] = digest(src)
    files = ["erts/emulator/nifs/common/zlib_nif.c"] + ["erts/emulator/zlib/" + name for name in
             ("zlib.h", "zutil.h", "zutil.c", "deflate.c", "deflate.h", "trees.h", "trees.c",
              "inflate.h", "inflate.c", "inftrees.c", "inffast.c", "adler32.c", "crc32.c")]
    for path in files:
        record["sources"][path] = sha256(git_file(path)).hexdigest()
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
    if set(record["inputs"]) != {"Erlang.Runtime.dll", "Erlang.Otp.Stdlib.dll",
                                "Erlang.Terms.dll", "Erlang.Serialization.dll", "Erlang.Beam.Format.dll"}:
        raise SystemExit("Unexpected set of projects in the stripped build")

for name, script in [("contract", "capture"), ("lifetime", "lifetime")]:
    filename = "zlib_" + name + ".etf"
    oracle(tools / (script + ".escript"), work / filename, cwd=folder("otp-" + name))
    record["fixtures"][name] = match(tests / "Resources/Beam" / filename, work / filename)
save()

route = "Managed" if mode == "linked" else "Pure"
dest = folder(route)
if mode == "linked":
    linked(replay, route, work, first, cwd=dest)
else:
    run(dotnet, replay, route, work, cwd=dest, environment=dict(env, PATH=""))
result = record["routes"].setdefault(route, {})
for name in ("contract", "lifetime"):
    filename = "zlib_" + name + ".etf"
    result[name] = match(work / filename, dest / filename)
save()

matrix = folder("matrix")
oracle(here / "matrix.escript", matrix / "matrix.etf", cwd=matrix)
record["fixtures"]["matrix"] = digest(matrix / "matrix.etf")
outputs = sha256()
for index in range(1, 643):
    outputs.update((matrix / f"{index}.etf").read_bytes())
record["fixtures"]["outputs"] = outputs.hexdigest()
if record["fixtures"]["matrix"] != "97f94b81dbfddc028ebd9b9b038ac0483dfd5c7269eeeef5c3b18da19ff8e5b2" or (
    record["fixtures"]["outputs"] != "39a90a0a42e5eb5747f627699c5601cce570a7bb0aecee7e56eb46449b574386"):
    raise SystemExit("Different matrix inputs or outputs")
save()
if mode == "linked":
    probe = build("Matrix", f"-p:ReleaseRoot={first}")
    linked(probe, route, first, cwd=matrix)
else:
    probe = build("Matrix", f"-p:RepositoryRoot={second}", f"-p:CustomAfterMicrosoftCommonTargets={first}")
    for name, expected in record["inputs"].items():
        if digest(probe.parent / name) != expected:
            raise SystemExit("Different managed binary " + name)
    run(dotnet, probe, route, cwd=matrix, environment=dict(env, PATH=""))
if json.loads((matrix / ("matrix-" + route + ".json")).read_text()) != []:
    raise SystemExit("Matrix differences")
result["matrix"] = {"cases": 642, "inputCount": 38, "encoded": 642, "decoded": 642}
save()

if mode == "linked":
    suite = folder("suite")
    path = "lib/kernel/test/zlib_SUITE.erl"
    source = suite / Path(path).name
    source.write_bytes(git_file(path))
    record["sources"][path] = digest(source)
    run(otp / "bin/erlc.exe", "+deterministic", source.name, cwd=suite, environment=dict(env, ERL_FLAGS="+S 2:2 +A 2"))
    record["images"]["zlib_SUITE.beam"] = digest(suite / "zlib_SUITE.beam")
    run(otp / "bin/escript.exe", here / "suite.escript", "suite.etf", cwd=suite,
        environment=dict(env, ERL_FLAGS="+S 2:2 +A 2 -pa ."))
    record["fixtures"]["suite"] = digest(suite / "suite.etf")
    save()
    official = build("Suite", f"-p:ReleaseRoot={first}")
    callbacks = """api_open_close api_deflateInit api_deflateSetDictionary api_deflateReset api_deflate api_deflateEnd api_inflateInit api_inflateSetDictionary api_inflateGetDictionary api_inflateReset api_inflate2 api_inflate3 api_safeInflate api_inflateEnd api_un_compress api_un_zip api_g_un_zip intro only_allow_owner sub_heap_binaries otp_9981 checksum dictionary_usage large_deflate""".split()
    if full:
        linked(official, first, cwd=suite)
        result["suite"] = match(suite / "suite.etf", suite / "managed-suite.etf")
        result["suite"]["count"] = 25
    else:
        print("Running 24 callbacks. Use mode all for the separate api_deflateParams timetrap.", flush=True)
        linked(official, first, *callbacks, cwd=suite)
        result["suite"] = {"sha256": digest(suite / "managed-suite.etf"),
                           "bytes": (suite / "managed-suite.etf").stat().st_size,
                           "count": len(callbacks), "selected": callbacks,
                           "excluded": ["api_deflateParams"]}
    save()

    # Compare every remote zlib call from the original OTP callback separately.
    # This does not count the BEAM-on-.NET callback as passing.
    run(otp / "bin/escript.exe", here / "calls.escript", "calls.etf", cwd=suite,
        environment=dict(env, ERL_FLAGS="+S 2:2 +A 2 -pa ."))
    record["fixtures"]["calls"] = digest(suite / "calls.etf")
    calls = build("Calls", f"-p:ReleaseRoot={first}")
    linked(calls, route, first, cwd=suite)
    result["calls"] = match(suite / "calls.etf", suite / "calls-Managed.etf")
    result["calls"].update({"callback": "api_deflateParams", "streams": 1009, "calls": 6947})
    save()
