"""Exercise dirty CPU scheduler changes and accounting against OTP 29.2.1."""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tempfile


def run(args, label, env, cwd, expected=None):
    result = subprocess.run(args, env=env, cwd=cwd, timeout=600, capture_output=True)
    (work / (label + ".stdout")).write_bytes(result.stdout)
    (work / (label + ".stderr")).write_bytes(result.stderr)
    if result.returncode or (expected is not None and result.stdout.decode().splitlines() != [expected]):
        print(result.stdout[-1600:].decode(errors="replace"), result.stderr[-1600:].decode(errors="replace"))
        result.check_returncode()
        raise AssertionError(expected)
    if expected is not None:
        print(expected, flush=True)


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path)
parser.add_argument("escript", type=Path)
args = parser.parse_args()
host, escript = (arg.resolve(strict=True) for arg in (args.dotnet, args.escript))
erlc = escript.with_name("erlc" + escript.suffix)
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
root = Path.cwd()
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="scheduler-flag-", dir=root / "artifacts"))
print("Logs", work, flush=True)
fixtures = work / "fixtures"
isolated = work / "isolated"
fixtures.mkdir()
isolated.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="2")
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
profiles = {
    "single": ("+S 1:1 +A 1", "{1,1,1,1,10}"),
    "pair": ("+S 2:2", "{2,2,2,2,10}"),
    "legacy": ("+S 2:2 +SDcpu 1:1 +SDio 1", "{2,2,1,1,1}"),
    "proportional": ("+S 4:4 +SDcpu 3:3 +SDio 2", "{4,4,3,3,2}"),
    "symmetric": ("+S 4:4 +SDcpu 4:4 +SDio 2", "{4,4,4,4,2}"),
}
oracle = dict(env, ERL_FLAGS="+S 2:2", ERL_CRASH_DUMP=str(work / "oracle.dump"))
run([erlc, "-o", fixtures, source / "scheduler_protocol.erl"], "erlc", oracle, fixtures)
for name, (flags, state) in profiles.items():
    reference = fixtures / (name + ".etf")
    run([escript, source / "oracle.escript", fixtures, reference], "otp-" + name,
        dict(oracle, ERL_FLAGS=flags), fixtures, f"ok oracle profile={state} transitions=29")
    shutil.copyfile(reference, isolated / reference.name)

for mode in ("strict", "beam"):
    strict = mode == "strict"
    output = work / mode
    build = [host, "build", source / "Probe.csproj", "-m:1", "-c", "Release",
             "--artifacts-path", output, "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
             f"-p:RepositoryRoot={root}"]
    if strict:
        removal = (source.parent / "managed/NoOriginal.targets").resolve(strict=True)
        build.append(f"-p:CustomAfterMicrosoftCommonTargets={removal}")
    else:
        build.append("-p:AllowBeam=true")
    run(build, "build-" + mode, env, root)
    folder = output / "bin/Probe/release"
    print(mode, "runtime", hashlib.sha256((folder / "Erlang.Runtime.dll").read_bytes()).hexdigest(), flush=True)
    data = isolated if strict else fixtures
    for name, (_, state) in profiles.items():
        if not strict and name not in ("pair", "legacy"):
            continue
        run([host, folder / "Probe.dll", mode, data, name], mode + "-" + name,
            dict(env, PATH=""), data, f"ok {mode} profile={state} transitions=29 accounting=3")
