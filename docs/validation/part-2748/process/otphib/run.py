"""Invoke original hibernate_SUITE cases in isolated OTP 29.2.1 and mixed .NET VMs."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

CASES = ["messages_in_queue", "wake_up_and_bif_trap", "no_heap", "bad_args", "undefined_mfa", "min_heap_size", "basic", "dynamic_call"]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path)
parser.add_argument("oracle", type=Path)
parser.add_argument("otp_source", type=Path)
parser.add_argument("assemblies", type=Path)
parser.add_argument("--root", type=Path, default=Path.cwd())
parser.add_argument("--case", action="append", choices=CASES)
args = parser.parse_args()
if not __debug__: raise SystemExit("Use Python without -O")
source = Path(__file__).resolve().parent
base = args.root.resolve(strict=True)
dotnet, oracle, otp, assemblies = (path.resolve(strict=True) for path in (args.dotnet, args.oracle, args.otp_source, args.assemblies))
assert (oracle / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1"
cases = args.case or CASES[:5]
assert len(set(cases)) == len(cases)
(base / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="otp-hibernate-", dir=base / "artifacts"))
print("Logs", work, flush=True)
images, temp, output = work/"images", work/"tmp", work/"output"
for directory in (images, temp): directory.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="1",
           TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
otp_env = dict(env, ERL_FLAGS="+S 1:1 +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency",
               ERL_CRASH_DUMP=str(work/"oracle.dump"))

def call(argv, label, environment, seconds=45):
    try:
        result = subprocess.run(argv, cwd=work, env=environment, timeout=seconds, capture_output=True)
    except subprocess.TimeoutExpired as error:
        (work/(label+".stdout")).write_bytes(error.stdout or b"")
        (work/(label+".stderr")).write_bytes(error.stderr or b"")
        raise
    (work/(label+".stdout")).write_bytes(result.stdout)
    (work/(label+".stderr")).write_bytes(result.stderr)
    result.check_returncode()
    return result.stdout.decode(errors="replace").splitlines()

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

pinned = "OTP-29.2.1:erts/emulator/test/hibernate_SUITE.erl"
suite = images/"hibernate_SUITE.erl"
suite.write_bytes(subprocess.check_output(["git", "-C", otp, "show", pinned], env=env))
assert sha(suite) == "b3293969160589c17ac38c22506ee5514f451f462a7fbf3acad1d66cf59ff537"
suffix = ".exe" if os.name == "nt" else ""
call([oracle/"bin"/("erlc"+suffix), "-o", images, suite], "erlc", otp_env)
for module in ("erts_debug", "net_kernel", "io"):
    [image] = (oracle/"lib").glob("*/ebin/"+module+".beam")
    shutil.copyfile(image, images/image.name)
call([dotnet, "build", source/"Probe.csproj", "-m:1", "-c", "Release", "--artifacts-path", output,
      "-p:UseSharedCompilation=false", "-p:BuildInParallel=false", "-p:NuGetAudit=false",
      f"-p:RuntimeAssemblies={assemblies}"], "build", env, 120)
folder = output/"bin/Probe/release"
runtime = {path.name:sha(path) for path in folder.glob("Erlang.*.dll")}
assert all(runtime[name] == sha(assemblies/name) for name in runtime)
assert {"Erlang.Runtime.dll", "Erlang.Runtime.Beam.dll", "Erlang.Otp.Stdlib.dll"}.issubset(runtime)
report = {"source":pinned, "sourceSha256":sha(suite), "fixture":sha(source/"Program.cs"), "assemblies":runtime,
          "images":{path.name:sha(path) for path in images.glob("*.beam")}, "cases":[]}
failed = []
for name in cases:
    expected = "true" if name in ("no_heap", "wake_up_and_bif_trap") else "ok"
    entry = {"case":name, "expected":expected}
    expr = 'spawn(fun() -> receive after 30000 -> halt(71) end end),R=hibernate_SUITE:%s([]),io:format("~w ~w~n",[%s,R]),halt().' % (name, name)
    for mode, argv, config in [
        ("otp", [oracle/"bin"/("erl"+suffix), "-noshell", "-noinput", "-pa", images, "-eval", expr], otp_env),
        ("mixed", [dotnet, folder/"Probe.dll", name, images], dict(env, PATH=""))]:
        label = mode+"-"+name
        try:
            lines = call(argv, label, config)
            assert lines.count(name+" "+expected) == 1, (name, lines[-2:])
            entry[mode] = expected
        except (AssertionError, subprocess.CalledProcessError, subprocess.TimeoutExpired) as error:
            entry[mode+"Failure"] = str(error)
            failed.append(label)
        print(label, entry.get(mode, "failed"), flush=True)
    report["cases"].append(entry)
    (work/"matrix.json").write_text(json.dumps(report, indent=2)+"\n", encoding="utf-8")
if failed: raise SystemExit("Failed: "+", ".join(failed))
