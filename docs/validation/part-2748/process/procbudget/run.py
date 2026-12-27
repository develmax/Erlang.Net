"""Check compact hibernation with a real maximum heap and observed collector statistics."""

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
parser.add_argument("--root", type=Path, default=Path.cwd())

parser.add_argument("--otp-only", action="store_true", help="Collect and verify only native observations")
parser.add_argument("--reuse", type=Path, help="Rebuild this probe against the exact assemblies of a successful controlled run")
parser.add_argument("--strict", action="store_true", help="Require the opt-in managed-only runtime and an image-free build")
parser.add_argument("--profile", choices=("budget", "detail", "policy", "settled", "physical"), default="budget",
                    help="Original count-only comparison, extended counters, policy combinations delayed startup or physical slab samples")
args = parser.parse_args()
if args.otp_only and (args.reuse or args.strict):
    parser.error("--otp-only cannot include --strict or --reuse")
host, escript = (arg.resolve(strict=True) for arg in (args.dotnet, args.escript))
erlc = escript.with_name("erlc" + escript.suffix)
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
if not __debug__:
    raise SystemExit("Use Python without -O")
root = args.root.resolve(strict=True)
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="proc-budget-", dir=root / "artifacts"))
print("Logs", work, flush=True)
fixtures, isolated = work / "fixtures", work / "isolated"
fixtures.mkdir()
isolated.mkdir()
temp = work / "tmp"
temp.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT=str(args.build_workers),
           TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
for key in ("ProcSleepReferences", "ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)


def flags(normal):
    return dict(env, ERL_FLAGS=f"+S {normal}:{normal} +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency",
                ERL_CRASH_DUMP=str(work / "oracle.dump"))


profile = args.profile
project = source if profile == "budget" else source / ("policy" if profile in ("settled", "physical") else profile)
count_saved = "0"
size = 288 if profile in ("policy", "settled", "physical") else 40
reference_worker = project / ("settled.escript" if profile in ("settled", "physical") else "oracle.escript")
configuration = "Debug" if args.debug else "Release"
prior = []
if args.reuse:
    reuse = args.reuse.resolve(strict=True)
    prior = json.loads((reuse / "matrix.json").read_text(encoding="utf-8"))
    assert prior and all(row["profile"] == "controlled" and row["configuration"] == configuration
                         and "proof" in row and "failure" not in row for row in prior)
matrix, failed = [], []
worker = project / "proc_budget.erl"
run([erlc, "-o", fixtures, worker], "erlc", flags(1), fixtures)
run([escript, project / "verify.escript", "code", fixtures / "proc_budget.beam", count_saved],
    "code", flags(1), fixtures, f"ok worker allocate={count_saved}")
for count in (1, 2):
    reference = fixtures / f"n{count}.etf"
    run([escript, reference_worker, fixtures, reference],
        f"oracle-{count}", flags(count), fixtures, f"ok otp rows={size}")
    run([escript, project / "verify.escript", reference, reference, "otp", count_saved],
        f"invariants-{count}", flags(count), fixtures, f"ok otp exact={size}")
if args.otp_only:
    raise SystemExit(0)

for build_type in (("mixed", "strict") if args.strict else ("mixed",)):
    strict = build_type == "strict"
    target = work / build_type
    build = [host, "build", project / "Probe.csproj", "-m:1", "-c", configuration,
             "--artifacts-path", target, "-p:UseSharedCompilation=false", "-p:BuildInParallel=false",
             "-p:NuGetAudit=false", f"-p:RepositoryRoot={root}"]
    if args.reuse:
        original = reuse / build_type / "bin/Probe" / configuration.lower()
        original_assemblies = {f.name: digest(f) for f in original.glob("Erlang.*.dll")}
        covered = [row for row in prior if (row["lane"] == "strict") == strict]
        assert len(covered) == (2 if strict else 4)
        assert all(row["assemblies"] == original_assemblies for row in covered)
        build.append(f"-p:ProcSleepReferences={original}")
    elif strict:
        removal = (source.parents[2] / "part-2747/managed/NoOriginal.targets").resolve(strict=True)
        build.append(f"-p:CustomAfterMicrosoftCommonTargets={removal}")
    else:
        build.append("-p:AllowBeam=true")
    run(build, "build-" + build_type, env, root)
    folder = target / "bin/Probe" / configuration.lower()
    assemblies = {f.name: digest(f) for f in folder.glob("Erlang.*.dll")}
    assert "Erlang.Runtime.dll" in assemblies and "Erlang.Otp.Stdlib.dll" in assemblies
    assert "Erlang.Otp.Kernel.dll" in assemblies
    assert ("Erlang.Runtime.Beam.dll" in assemblies) != strict
    if args.reuse:
        assert assemblies == original_assemblies
    print(build_type, "runtime", assemblies["Erlang.Runtime.dll"], flush=True)
    for mode in (("strict",) if strict else ("managed", "beam")):
        for count in (1, 2):
            label = mode + f"-n{count}"
            data = (isolated if strict else work) / label
            data.mkdir()
            reference = fixtures / f"n{count}.etf"
            shutil.copyfile(reference, data / "oracle.etf")
            if mode == "beam":
                shutil.copyfile(fixtures / "proc_budget.beam", data / "proc_budget.beam")
            actual = data / (mode + ".etf")
            entry = dict(profile=profile, configuration=configuration, assemblies=assemblies, lane=mode,
                         workers=count, source=digest(worker), probe=digest(project / "Program.cs"),
                         oracle=digest(reference_worker), verifier=digest(project / "verify.escript"),
                         images={f.name:digest(f) for f in data.glob("*.beam")}, oracleEtf=digest(reference))
            try:
                result = run([host, folder / "Probe.dll", mode, data], label,
                             dict(env, PATH="", PROFILE=profile, DOTNET_PROCESSOR_COUNT=str(count)), data,
                             f"ok {mode} rows={size}")
                proof = run([escript, project / "verify.escript", reference, actual, label, count_saved],
                            "verify-" + label, flags(count), fixtures, f"ok {label} exact={size}")
                entry.update(result=result[0], proof=proof[0])
            except (AssertionError, subprocess.CalledProcessError, subprocess.TimeoutExpired) as error:
                entry["failure"] = str(error)
                failed.append(label)
            if actual.is_file():
                entry["actualEtf"] = digest(actual)
            matrix.append(entry)
            (work / "matrix.json").write_text(json.dumps(matrix, indent=2) + "\n", encoding="utf-8")
assert len(matrix) == (6 if args.strict else 4)
if failed:
    raise SystemExit("Comparisons failed: " + ", ".join(failed))
