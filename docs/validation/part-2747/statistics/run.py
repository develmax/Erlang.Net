"""Exercise all 20 OTP 29.2.1 statistics selectors in independent VM processes."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile


def run(argv, label, env, cwd, expected=None):
    result = subprocess.run(argv, env=env, cwd=cwd, timeout=900, capture_output=True)
    (work / (label + ".stdout")).write_bytes(result.stdout)
    (work / (label + ".stderr")).write_bytes(result.stderr)
    lines = result.stdout.decode(errors="replace").splitlines()
    if result.returncode or (expected is not None and lines != [expected]):
        print(result.stdout[-1800:].decode(errors="replace"), result.stderr[-1800:].decode(errors="replace"))
        result.check_returncode()
        raise AssertionError((label, expected, lines))
    if expected is not None:
        print(expected, flush=True)
    return lines


def digest(file):
    return hashlib.sha256(file.read_bytes()).hexdigest()


def verify_clr(path):
    values = json.loads(path.read_text())
    assert [row["phase"] for row in values] == [
        "initial", "idle_reset", "enabled", "work", "enabled_reset", "offline", "restored", "disabled", "final_reset"]
    for row in values:
        assert row["allocatedBytes"] > 0 and row["liveBytesEstimate"] > 0
        assert row["stopwatchFrequency"] > 0
        assert len(row["collections"]) and all(x >= 0 for x in row["collections"])
    for old, new in zip(values, values[1:]):
        assert old["stopwatchFrequency"] == new["stopwatchFrequency"] and old["stopwatch"] <= new["stopwatch"]
        assert old["allocatedBytes"] <= new["allocatedBytes"]
        assert all(x <= y for x, y in zip(old["collections"], new["collections"], strict=True))
    assert values[-1]["allocatedBytes"] > values[0]["allocatedBytes"]


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path)
parser.add_argument("escript", type=Path)
parser.add_argument("--debug", action="store_true")
parser.add_argument("--reductions", action="store_true", help="Check normal schedule-out and independent reduction cursors")
parser.add_argument("--trace-io", action="store_true", help="Trace genuine IO replies by scheduler")
parser.add_argument("--build-workers", type=int, choices=(1, 2), default=2)
parser.add_argument("--require-identical-participants", action="store_true",
                    help="Report all rows and then fail if the worker populations differ")
args = parser.parse_args()
host, escript = (arg.resolve(strict=True) for arg in (args.dotnet, args.escript))
erlc = escript.with_name("erlc" + escript.suffix)
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
if not __debug__:
    raise SystemExit("Use Python without -O")
root = Path.cwd()
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="statistics-", dir=root / "artifacts"))
print("Logs", work, flush=True)
fixtures, isolated = work / "fixtures", work / "isolated"
fixtures.mkdir()
isolated.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT=str(args.build_workers))
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
shape = "samples=180 invalid=52 actions=16"
oracle = dict(env, ERL_FLAGS="+S 2:2 +SDcpu 1:1 +SDio 1 +A 1", ERL_CRASH_DUMP=str(work / "oracle.dump"))
run([erlc, "-o", fixtures, source / "statistics_protocol.erl"], "erlc", oracle, fixtures)
profiles = {"n1": (1, 1, 1), "n2": (2, 1, 1), "dirty": (2, 2, 2)}
for name, (normal, cpu, io) in profiles.items():
    reference = fixtures / (name + ".etf")
    flags = dict(oracle, ERL_FLAGS=f"+S {normal}:{normal} +SDcpu {cpu}:{cpu} +SDio {io} +A 1")
    run([escript, source / "oracle.escript", fixtures, reference], "otp-" + name,
        flags, fixtures, f"ok oracle {shape}")
    shutil.copyfile(reference, isolated / reference.name)
extras = {}
if args.reductions:
    extras["reductions"] = ("reductions", "reduction_protocol", [1])
if args.trace_io:
    extras["io-trace"] = ("ioobserve", "io_trace_protocol", [1, 2])
for profile, (subdir, caller, schedules) in extras.items():
    extra = source.parent / subdir
    run([erlc, "-o", fixtures, extra / (caller + ".erl")], "erlc-" + profile, oracle, fixtures)
    for normal in schedules:
        key = f"{profile}-{normal}"
        reference = fixtures / (key + ".etf")
        flags = dict(oracle, ERL_FLAGS=f"+S {normal}:{normal} +SDcpu 1:1 +SDio 1 +A 1")
        run([escript, extra / "oracle.escript", fixtures, reference], "otp-" + key, flags, fixtures)
configuration = "Debug" if args.debug else "Release"
matrix = []
supplemental = []
for mode in ("strict", "beam"):
    strict = mode == "strict"
    output = work / mode
    build = [host, "build", source / "Probe.csproj", "-m:1", "-c", configuration,
             "--artifacts-path", output, "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
             f"-p:RepositoryRoot={root}"]
    if strict:
        removal = (source.parent / "managed/NoOriginal.targets").resolve(strict=True)
        build.append(f"-p:CustomAfterMicrosoftCommonTargets={removal}")
    else:
        build.append("-p:AllowBeam=true")
    run(build, "build-" + mode, env, root)
    folder = output / "bin/Probe" / configuration.lower()
    runtime = digest(folder / "Erlang.Runtime.dll")
    print(mode, "runtime", runtime, flush=True)
    data = isolated if strict else fixtures
    for lane in (mode, mode + "-service"):
        for name, (normal, cpu, io) in profiles.items():
            base = lane + "-" + name
            reference = fixtures / (name + ".etf")
            actual, clr = data / (base + ".etf"), data / (base + "-clr.json")
            run([host, folder / "Probe.dll", lane, data, name], base,
                dict(env, PATH="", DOTNET_PROCESSOR_COUNT=str(normal)), data, f"ok {lane} {shape}")
            verify_clr(clr)
            result = run([escript, source / "verify.escript", reference, actual, lane],
                         "verify-" + base, oracle, fixtures)
            assert len(result) == 3, result
            assert result[0] == (f"ok {lane} stable=68 dynamic_samples=180 selectors=20 phases=9 "
                                 f"config={{{normal},{cpu},{io}}}"), result
            assert result[1].startswith("participants otp="), result
            assert result[2] in {"participant_identity_equal=true", "participant_identity_equal=false"}, result
            same = result[2].endswith("=true")
            print(*result, sep="\n", flush=True)
            matrix.append(dict(configuration=configuration, runtime=runtime, lane=lane, profile=name,
                               oracleEtf=digest(reference), rootEtf=digest(reference.with_suffix(".etf.roots")),
                               actualEtf=digest(actual), clrJson=digest(clr),
                               proof=result[0], participants=result[1], participantIdentityEqual=same))
            (work / "matrix.json").write_text(json.dumps(matrix, indent=2) + "\n", encoding="utf-8")
        for profile, (subdir, caller, schedules) in extras.items():
            if profile == "reductions" and lane.endswith("-service"):
                continue
            extra = source.parent / subdir
            for normal in schedules:
                key = f"{profile}-{normal}"
                label = lane + "-" + key
                reference, actual = fixtures / (key + ".etf"), data / (label + ".etf")
                run([host, folder / "Probe.dll", lane, data, profile], label,
                    dict(env, PATH="", DOTNET_PROCESSOR_COUNT=str(normal)), data, f"ok {label}")
                proof = run([escript, extra / "verify.escript", reference, actual],
                            "verify-" + label, oracle, fixtures)
                assert len(proof) == 1 and proof[0].startswith("ok "), proof
                print(label, proof[0], flush=True)
                supplemental.append(dict(configuration=configuration, runtime=runtime, lane=lane,
                                         profile=key, callerBeam=digest(fixtures / (caller + ".beam")),
                                         oracleEtf=digest(reference), actualEtf=digest(actual), proof=proof[0]))
                (work / "supplemental.json").write_text(json.dumps(supplemental, indent=2) + "\n", encoding="utf-8")
if len(matrix) != 12:
    raise SystemExit("Incomplete statistics matrix")
if len(supplemental) != 2 * int(args.reductions) + 8 * int(args.trace_io):
    raise SystemExit("Incomplete supplemental matrix")
different = sum(not item["participantIdentityEqual"] for item in matrix)
print(f"verified={len(matrix)} differing_participant_populations={different}")
if args.require_identical_participants and different:
    raise SystemExit("The worker populations differ. See matrix.json for each exact difference.")
