"""Compare time offset finalization and clock_service notifications with OTP 29.2.1."""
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
parser.add_argument("--observe-correction", action="store_true", help="Also wait for a real periodic VM clock sample")
args = parser.parse_args()
host, escript = (arg.resolve(strict=True) for arg in (args.dotnet, args.escript))
erlc = escript.with_name("erlc" + escript.suffix)
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
root = Path.cwd()
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="clock-flag-", dir=root / "artifacts"))
print("Logs", work, flush=True)
fixtures = work / "fixtures"
isolated = work / "isolated"
fixtures.mkdir()
isolated.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="2")
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
profiles = {
    "multi_time_warp": ("+S 2:2", "first=volatile next=volatile invalid=14 signals=0"),
    "single_time_warp": ("+S 2:2 +C single_time_warp", "first=preliminary next=final invalid=14 signals=6"),
    "no_time_warp": ("+S 2:2 +C no_time_warp", "first=final next=final invalid=14 signals=0"),
}
oracle = dict(env, ERL_FLAGS="+S 2:2", ERL_CRASH_DUMP=str(work / "oracle.dump"))
run([erlc, "-o", fixtures, source / "clock_protocol.erl"], "erlc", oracle, fixtures)
for name, (flags, state) in profiles.items():
    reference = fixtures / (name + ".etf")
    run([escript, source / "oracle.escript", fixtures, reference], "otp-" + name,
        dict(oracle, ERL_FLAGS=flags), fixtures, f"ok oracle mode={name} {state}")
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
        run([host, folder / "Probe.dll", mode, data, name], mode + "-" + name,
            dict(env, PATH=""), data, f"ok {mode} mode={name} {state}")
    if strict and args.observe_correction:
        name = "multi_time_warp"
        run([host, folder / "Probe.dll", mode, data, name, "--observe-correction"], "periodic",
            dict(env, PATH=""), data, f"ok {mode} mode={name} {profiles[name][1]} synthetic=1 periodic=1")
