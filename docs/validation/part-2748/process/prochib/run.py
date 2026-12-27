"""Check the OTP 29.2.1 proc_lib hibernation, retained arguments and repeated wake-up."""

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
parser.add_argument("--raw", choices=("source", "metadata", "dynamic"), help="Run an original atom-key profile. Any mismatch fails.")
parser.add_argument("--otp-only", action="store_true", help="Collect native raw observations without any .NET comparison")
parser.add_argument("--reuse", type=Path, help="Rebuild a raw probe against the exact assemblies of a successful controlled run")
parser.add_argument("--strict", action="store_true", help="Require the opt-in managed-only runtime and an image-free build")
args = parser.parse_args()
if args.otp_only and (not args.raw or args.reuse or args.strict):
    parser.error("--otp-only requires --raw and cannot include --strict or --reuse")
host, escript = (arg.resolve(strict=True) for arg in (args.dotnet, args.escript))
erlc = escript.with_name("erlc" + escript.suffix)
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
if not __debug__:
    raise SystemExit("Use Python without -O")
root = args.root.resolve(strict=True)
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="proc-sleep-", dir=root / "artifacts"))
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


project = source / "raw" if args.raw else source
size = 138 if args.raw else 161
profile = args.raw or "controlled"
configuration = "Debug" if args.debug else "Release"
prior = []
if args.reuse:
    if not args.raw:
        raise SystemExit("--reuse applies to --raw only")
    reuse = args.reuse.resolve(strict=True)
    prior = json.loads((reuse / "matrix.json").read_text(encoding="utf-8"))
    assert prior and all(row["profile"] == "controlled" and row["configuration"] == configuration
                         and "proof" in row and "failure" not in row for row in prior)
matrix, failed = [], []
worker = project / "proc_pause.erl"
run([erlc, *(["-DDYNAMIC"] if args.raw == "dynamic" else []), "-o", fixtures, worker], "erlc", flags(2), fixtures)
if args.raw:
    run([erlc, "-o", fixtures, project / "proc_buckets.erl"], "erlc-buckets", flags(1), fixtures)
for count in (1, 2):
    run([escript, project / "oracle.escript", fixtures, fixtures / f"n{count}.etf", *([args.raw] if args.raw else [])],
        f"oracle-{count}", flags(count), fixtures,
        f"ok otp rows={size}")

if args.raw:
    # A lexical change in an Erlang controller can intern more atoms before
    # loading the identical worker. Only rename the post-capture variable
    # and invoke the equivalent exported alias of the diagnostic function.
    controls = []
    if args.raw == "dynamic":
        text = (project / "oracle.escript").read_text(encoding="utf-8")
        alternate = fixtures / "alternate.escript"
        for old, new in (("{module,M}=code:load_abs", "{module,Probe}=code:load_abs"),
                         ("ok=M:main(Path", "ok=Probe:observe(Path")):
            assert text.count(old) == 1
            text = text.replace(old, new)
        alternate.write_text(text, encoding="utf-8", newline="\n")
    for count in (1, 2):
        reference = fixtures / f"n{count}.etf"
        homes = reference.with_suffix(".etf.homes").read_text(encoding="utf-8").strip()
        row = dict(profile=profile, workers=count, worker=digest(fixtures / "proc_pause.beam"),
                   oracle=digest(project / "oracle.escript"), oracleEtf=digest(reference), oracleHomes=homes)
        if args.raw == "dynamic":
            other = fixtures / f"alternate-{count}.etf"
            run([escript, alternate, fixtures, other, profile], f"order-{count}", flags(count), fixtures,
                f"ok otp rows={size}")
            summary = run([escript, source / "analyze.escript", reference, other],
                          f"order-delta-{count}", flags(count), fixtures)
            changed = other.with_suffix(".etf.homes").read_text(encoding="utf-8").strip()
            row.update(alternate=digest(alternate), alternateEtf=digest(other), alternateHomes=changed, delta=summary)
        print(row, flush=True)
        controls.append(row)
    (work / "native.json").write_text(json.dumps(controls, indent=2) + "\n", encoding="utf-8")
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
                shutil.copyfile(fixtures / "proc_pause.beam", data / "proc_pause.beam")
            actual = data / (mode + ".etf")
            entry = dict(profile=profile, configuration=configuration, assemblies=assemblies, lane=mode,
                         workers=count, source=digest(worker), probe=digest(project / "Program.cs"),
                         oracle=digest(project / "oracle.escript"), verifier=digest(source / "verify.escript"),
                         images={f.name:digest(f) for f in data.glob("*.beam")}, oracleEtf=digest(reference))
            try:
                result = run([host, folder / "Probe.dll", mode, data], label,
                             dict(env, PATH="", PROFILE=profile, DOTNET_PROCESSOR_COUNT=str(count)), data,
                             f"ok {mode} rows={size}")
                proof = run([escript, source / "verify.escript", reference, actual, label, profile],
                            "verify-" + label, flags(count), fixtures, f"ok {label} exact={size}")
                entry.update(result=result[0], proof=proof[0])
            except (AssertionError, subprocess.CalledProcessError, subprocess.TimeoutExpired) as error:
                entry["failure"] = str(error)
                failed.append(label)
            if actual.is_file():
                entry["actualEtf"] = digest(actual)
                if args.raw:
                    summary = run([escript, source / "analyze.escript", reference, actual],
                                  "analyze-" + label, flags(count), fixtures)
                    homes = reference.with_suffix(".etf.homes").read_text(encoding="utf-8").strip()
                    local = (work / (label + ".stderr")).read_text(encoding="utf-8", errors="replace")
                    slots = [line for line in local.splitlines() if line.startswith("bucket ")]
                    entry.update(summary=summary, analyzer=digest(source / "analyze.escript"),
                                 dictionaryProbe=digest(project / "proc_buckets.erl"),
                                 oracleHomes=homes, workerHomes=slots)
                    print(label, summary, flush=True)
            matrix.append(entry)
            (work / "matrix.json").write_text(json.dumps(matrix, indent=2) + "\n", encoding="utf-8")
assert len(matrix) == (6 if args.strict else 4)
if failed:
    raise SystemExit("Comparisons failed: " + ", ".join(failed))
