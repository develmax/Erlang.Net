"""Compare flagaudit controls with OTP 29.2.1."""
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
parser.add_argument("--include-open", action="store_true",
                    help="Also check 25 physical-control rows and fail if any differ")
parser.add_argument("--unbound", action="store_true", help="Verify unbound notices, readback and offline lanes")
parser.add_argument("--owners", action="store_true",
                    help="Check 48 live allocator requests and retain failures from both builds")
args = parser.parse_args()
host, escript = (arg.resolve(strict=True) for arg in (args.dotnet, args.escript))
erlc = escript.with_name("erlc" + escript.suffix)
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
root = Path.cwd()
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="flagaudit-", dir=root / "artifacts"))
print("Logs", work, flush=True)
fixtures = work / "fixtures"
isolated = work / "isolated"
fixtures.mkdir()
isolated.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="2")
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
summary="rows=423 errors=276"
oracle = dict(env, ERL_FLAGS="+S 2:2 +SDcpu 1:1 +SDio 1", ERL_CRASH_DUMP=str(work / "oracle.dump"))
run([erlc, "-o", fixtures, source / "flag_protocol.erl"], "erlc", oracle, fixtures)
profiles={"oracle":(2,summary), "oracle-1":(1, summary), "allocators":(2,"rows=96 errors=44")}
profiles["threshold"] = (2, "rows=20 errors=5")
if args.unbound:
    profiles["unbound"] = (2, "rows=11 errors=5")
for name,(lanes,shape) in profiles.items():
    reference=fixtures/(name+".etf")
    flags=dict(oracle,ERL_FLAGS=f"+S {lanes}:{lanes} +SDcpu 1:1 +SDio 1")
    options=[name] if name in {"allocators", "unbound", "threshold"} else []
    run([escript, source/"oracle.escript", fixtures, reference, *options], "otp-"+name,
        flags, fixtures, f"ok oracle {shape}")
    shutil.copyfile(reference, isolated / reference.name)
diagnostics = {}
if args.include_open:
    diagnostics["open"] = (25, 1)
if args.owners:
    diagnostics["owners"] = (48, 12)
for profile, (count, errors) in diagnostics.items():
    reference = fixtures / (profile + ".etf")
    run([escript, source / "oracle.escript", fixtures, reference, profile], "otp-" + profile,
        oracle, fixtures, f"ok oracle rows={count} errors={errors}")
    shutil.copyfile(reference, isolated / reference.name)
remaining_failed=False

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
    for name,(lanes,shape) in profiles.items():
        run([host, folder / "Probe.dll", mode, data, name], mode+"-"+name,
            dict(env, PATH="",DOTNET_PROCESSOR_COUNT=str(lanes)), data, f"ok {mode} {shape}")
        run([escript, source/"verify.escript", fixtures/(name+".etf"), data/(mode+"-"+name+".etf")],
            "verify-"+mode+"-"+name, oracle, fixtures, "ok OTP exact terms and deterministic encoding")
        expected_bytes=(fixtures/(name+".etf")).read_bytes()
        actual_bytes=(data/(mode+"-"+name+".etf")).read_bytes()
        print(f"raw {mode} normal={lanes} equal={expected_bytes == actual_bytes} "
              f"otp={hashlib.sha256(expected_bytes).hexdigest()} observed={hashlib.sha256(actual_bytes).hexdigest()}", flush=True)
    for profile, (count, _) in diagnostics.items():
        r = subprocess.run([host, folder / "Probe.dll", mode, data, profile], cwd=data,
                           env=dict(env, PATH=""), timeout=180, capture_output=True)
        (work / (mode + "-" + profile + ".stdout")).write_bytes(r.stdout)
        (work / (mode + "-" + profile + ".stderr")).write_bytes(r.stderr)
        response = r.stdout.decode().splitlines()
        prefix = f"remaining {mode} rows={count} differences="
        if len(response) != 1 or not response[0].startswith(prefix):
            raise RuntimeError(f"Unexpected output from {mode} {profile}")
        differences = int(response[0][len(prefix):])
        if not 0 <= differences <= count or r.returncode != (2 if differences else 0):
            raise RuntimeError(f"Unexpected failure in {mode} {profile}")
        print(profile, response[0], flush=True)
        if differences:
            remaining_failed = True
        else:
            run([escript, source / "verify.escript", fixtures / (profile + ".etf"),
                 data / (mode + "-" + profile + ".etf")], "verify-" + mode + "-" + profile, oracle, fixtures,
                "ok OTP exact terms and deterministic encoding")
if remaining_failed:
    raise SystemExit("Physical-control mismatches retained. See *-open.stderr and *-owners.stderr.")
