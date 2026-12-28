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
tools = root / "tools/Validation/Erlang.CompressedFileCompatibility"
foundation = root / "src/Otp/Original/Foundation"
stdlib = foundation / "Erlang.Otp.Stdlib.Beam/Otp"
kernel = foundation / "Erlang.Otp.Kernel.Beam/Otp"
erts = foundation / "Erlang.Otp.Erts.Beam/Otp"
if (otp / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
(root / "artifacts").mkdir(exist_ok=True)
work = Path(mkdtemp(prefix="compressed-file-" + mode + "-", dir=root / "artifacts"))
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
    for app, directory, prefix, modules in [
        ("stdlib", stdlib, "lib/stdlib/src", ["io","timer","gen","gen_statem","proc_lib","sys","maps"]),
        ("kernel", kernel / "src", "lib/kernel/src", ["file","file_server","file_io_server","raw_file_io","raw_file_io_list","raw_file_io_delayed","raw_file_io_compressed","raw_file_io_deflate","raw_file_io_inflate"]),
        ("erts", erts / "src", "erts/preloaded/src", ["prim_file","prim_buffer","zlib"]),
    ]:
        for module in modules:
            path = prefix + "/" + module + ".erl"
            src = directory / (module + ".erl")
            if git_file(path) != src.read_bytes():
                raise SystemExit(f"Different retained source {path}")
            record["sources"][path] = digest(src)
            if module in {"file","io","timer","raw_file_io","raw_file_io_list","raw_file_io_delayed","raw_file_io_compressed","raw_file_io_deflate","raw_file_io_inflate"}:
                original, = otp.glob(f"lib/{app}-*/ebin/{module}.beam")
                image = (stdlib if app == "stdlib" else kernel / "ebin") / original.name
                record["images"][image.name] = match(original, image)["sha256"]
    for suffix in ["common/zlib_nif.c","common/prim_buffer_nif.c", "common/prim_file_nif.c", "common/prim_file_nif.h",
                   "win32/win_prim_file.c", "unix/unix_prim_file.c"]:
        path = "erts/emulator/nifs/" + suffix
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
    if set(record["inputs"]) != {"Erlang.Runtime.dll", "Erlang.Otp.Stdlib.dll", "Erlang.Otp.Kernel.dll",
                                "Erlang.Terms.dll", "Erlang.Serialization.dll", "Erlang.Beam.Format.dll"}:
        raise SystemExit("Unexpected set of projects in the stripped build")

for name, script in [("contract", "capture"), ("lifetime", "lifetime"), ("control","control")]:
    filename = "compressed_file_" + name + ".etf"
    oracle(tools / (script + ".escript"), work / filename, cwd=folder("otp-" + name))
    record["fixtures"][name] = match(tests / "Resources/Beam" / filename, work / filename)
position = work / "local_file_relative.etf"
oracle(root / "tools/Validation/Erlang.LocalFileCompatibility/relative.escript", position, cwd=folder("otp-relative"))
record["fixtures"]["position"] = match(tests / "Resources/Beam" / position.name, position)
save()
failures = []
for route in (("Managed", "Beam") if mode != "pure" else ("Pure",)):
    dest = folder(route)
    result = record["routes"].setdefault(route, {})
    contract, life = work / "compressed_file_contract.etf", work / "compressed_file_lifetime.etf"
    control = work / "compressed_file_control.etf"
    try:
        if mode != "pure":
            linked(replay, route, position, first, stdlib, kernel / "ebin", "-", "-", "position", cwd=dest)
            linked(replay, route, contract, first, stdlib, kernel / "ebin", life, control, cwd=dest)
        else:
            run(dotnet, replay, route, position, "-", "-", "-", "-", "-", "position", cwd=dest, environment=dict(env, PATH=""))
            run(dotnet, replay, route, contract, "-", "-", "-", life, control, cwd=dest, environment=dict(env, PATH=""))
        result["position"] = match(position, dest / (route + "-relative.etf"))
        result["contract"] = match(contract, dest / (route + ".etf"))
        result["lifetime"] = match(life, dest / (route + "-lifetime.etf"))
        result["control"] = match(control, dest / (route + "-control.etf"))
    except subprocess.CalledProcessError as error:
        failures.append(route)
        result["failure"] = error.returncode
    save()

if mode == "linked":
    suite = folder("suite")
    files = ["lib/kernel/test/file_SUITE.erl"] + ["lib/kernel/test/file_SUITE_data/" + name for name in
             ("realmen.html", "realmen.html.gz", "corrupted.gz", "cooked_tar_problem.tar.gz")]
    for path in files:
        dest = suite / Path(path).name
        dest.write_bytes(git_file(path))
        record["sources"][path] = digest(dest)
    run(otp / "bin/erlc.exe", "+deterministic", "file_SUITE.erl", cwd=suite, environment=dict(env, ERL_FLAGS="+S 2:2 +A 2"))
    record["images"]["file_SUITE.beam"] = digest(suite / "file_SUITE.beam")
    oracle(here / "suite.escript", suite, work / "suite.etf", cwd=folder("otp-suite"))
    record["fixtures"]["suite"] = digest(work / "suite.etf")
    official = build("Suite", f"-p:ReleaseRoot={first}")
    for route in ("Managed", "Beam"):
        dest = work / (route + "-suite.etf")
        linked(official, route, first, stdlib, kernel / "ebin", suite, dest, cwd=folder(route + "-suite"))
        record["routes"][route]["suite"] = match(work / "suite.etf", dest)
        save()
if failures:
    raise SystemExit("Failed replay processes " + ", ".join(failures))
