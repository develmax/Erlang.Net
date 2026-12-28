"""Check the OTP 29.2.1 process reduction budget, direct BIF and BEAM calls."""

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


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path)
parser.add_argument("escript", type=Path)
parser.add_argument("--debug", action="store_true")
parser.add_argument("--build-workers", type=int, choices=(1, 2), default=2)
parser.add_argument("--require-exact-costs", action="store_true", help="Require every raw mixed process counter to equal OTP")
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
work = Path(tempfile.mkdtemp(prefix="contextreds-", dir=root / "artifacts"))
print("Logs", work, flush=True)
fixtures, isolated = work / "fixtures", work / "isolated"
fixtures.mkdir()
isolated.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT=str(args.build_workers))
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
def flags(normal):
    return dict(env, ERL_FLAGS=f"+S {normal}:{normal} +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency",
                ERL_CRASH_DUMP=str(work / "oracle.dump"))


run([erlc, "+deterministic", "-o", fixtures, source / "context_reductions.erl"], "erlc", flags(1), fixtures)
for normal in (1, 2):
    reference = fixtures / f"n{normal}.etf"
    run([escript, source / "oracle.escript", fixtures, reference], f"otp-n{normal}", flags(normal), fixtures)
    shutil.copyfile(reference, isolated / reference.name)
configuration = "Debug" if args.debug else "Release"
matrix = []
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
    for lane in (["strict"] if strict else ["beam", "entry"]):
        for normal in (1, 2):
            name = f"n{normal}"
            label = lane + "-" + name
            reference = fixtures / (name + (".etf.direct" if lane == "entry" else ".etf"))
            actual = data / (label + ".etf")
            observed = run([host, folder / "Probe.dll", lane, data, name], label,
                           dict(env, PATH="", DOTNET_PROCESSOR_COUNT=str(normal)), data)
            invalid = 8 if strict else 16
            assert len(observed) == 25 and observed[-1] == f"ok {lane} samples=24 invalid={invalid}"
            verified = run([escript, source / "verify.escript", reference, actual, lane],
                           "verify-" + label, flags(normal), fixtures)
            assert verified[0].startswith(f"ok {lane} rows=24 stacks={invalid} exact_cost_rows=")
            exact = int(verified[0].split("=")[-1])
            assert 0 <= exact <= 24 and len(verified) == 25 - exact
            print(name, verified[0], flush=True)
            matrix.append(dict(configuration=configuration, runtime=runtime, lane=lane, profile=name,
                               callerBeam=digest(fixtures / "context_reductions.beam"),
                               oracleEtf=digest(reference), actualEtf=digest(actual),
                               proof=verified[0], exactCostRows=exact, differences=verified[1:]))
            (work / "matrix.json").write_text(json.dumps(matrix, indent=2) + "\n", encoding="utf-8")
assert len(matrix) == 6
if args.require_exact_costs and any(row["exactCostRows"] != 24 for row in matrix if row["lane"] in ("beam", "entry")):
    raise SystemExit("Raw mixed process costs differ. See matrix.json for each exact difference.")
