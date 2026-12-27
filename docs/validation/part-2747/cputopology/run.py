"""Compare cputopology controls with OTP 29.2.1."""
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
work = Path(tempfile.mkdtemp(prefix="cputopology-", dir=root / "artifacts"))
print("Logs", work, flush=True)
fixtures = work / "fixtures"
isolated = work / "isolated"
fixtures.mkdir()
isolated.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="2")
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
summary="rows=84 warnings=33 errors=50"
oracle = dict(env, ERL_FLAGS="+S 2:2", ERL_CRASH_DUMP=str(work / "oracle.dump"))
run([erlc, "-o", fixtures, source / "topology_protocol.erl"], "erlc", oracle, fixtures)
for profile in ("w","i","e"):
    reference=fixtures/(profile+".etf")
    flags=oracle if profile=="w" else dict(oracle,ERL_FLAGS="+S 2:2 +W "+profile)
    run([escript, source/"oracle.escript", fixtures, reference], "otp-"+profile,
        flags, fixtures, f"ok oracle {summary}")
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
    for profile in (("w","i","e") if strict else ("w",)):
        run([host, folder / "Probe.dll", mode, data, profile], mode+"-"+profile,
            dict(env, PATH=""), data, f"ok {mode} profile={profile} {summary}")
        expected_bytes=(fixtures/(profile+".etf")).read_bytes()
        actual_bytes=(data/(mode+"-"+profile+".etf")).read_bytes()
        print(f"raw {mode} profile={profile} equal={expected_bytes == actual_bytes} "
              f"otp={hashlib.sha256(expected_bytes).hexdigest()} observed={hashlib.sha256(actual_bytes).hexdigest()}", flush=True)
