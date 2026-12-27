"""Check local OTP 29.2.1 spawn admission, child policies, replies and exceptions."""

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
parser.add_argument("--strict", action="store_true", help="Require the opt-in managed-only runtime and an image-free build")
parser.add_argument("--capacity", action="store_true", help="Also exercise the full process table and monitor alias refusal")
args = parser.parse_args()
host, escript = (arg.resolve(strict=True) for arg in (args.dotnet, args.escript))
erlc = escript.with_name("erlc" + escript.suffix)
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
if not __debug__:
    raise SystemExit("Use Python without -O")
root = args.root.resolve(strict=True)
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="spawn-policy-", dir=root / "artifacts"))
print("Logs", work, flush=True)
fixtures, isolated = work / "fixtures", work / "isolated"
fixtures.mkdir()
isolated.mkdir()
temp = work / "tmp"
temp.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT=str(args.build_workers),
           TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
def flags(normal):
    return dict(env, ERL_FLAGS=f"+S {normal}:{normal} +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency",
                ERL_CRASH_DUMP=str(work / "oracle.dump"))



project = source
configuration = "Debug" if args.debug else "Release"
matrix, failed = [], []
worker = project / "launch_policy.erl"
run([erlc, "-o", fixtures, worker], "erlc", flags(2), fixtures)
for count in (1, 2):
    run([escript, project / "oracle.escript", fixtures, fixtures / f"n{count}.etf"],
        f"oracle-{count}", flags(count), fixtures,
        "ok otp rows=1040 success=668 stacks=214 async_errors=156")

for build_type in (("mixed", "strict") if args.strict else ("mixed",)):
    strict = build_type == "strict"
    target = work / build_type
    build = [host, "build", project / "Probe.csproj", "-m:1", "-c", configuration,
             "--artifacts-path", target, "-p:UseSharedCompilation=false", "-p:BuildInParallel=false",
             "-p:NuGetAudit=false", f"-p:RepositoryRoot={root}"]
    if strict:
        removal = (source.parent / "managed/NoOriginal.targets").resolve(strict=True)
        build.append(f"-p:CustomAfterMicrosoftCommonTargets={removal}")
    else:
        build.append("-p:AllowBeam=true")
    run(build, "build-" + build_type, env, root)
    folder = target / "bin/Probe" / configuration.lower()
    assemblies = {f.name: digest(f) for f in folder.glob("Erlang.*.dll")}
    assert "Erlang.Runtime.dll" in assemblies and "Erlang.Otp.Stdlib.dll" in assemblies
    assert ("Erlang.Runtime.Beam.dll" in assemblies) != strict
    print(build_type, "runtime", assemblies["Erlang.Runtime.dll"], flush=True)
    for mode in (("strict",) if strict else ("managed", "beam")):
        for count in (1, 2):
            label = mode + f"-n{count}"
            data = (isolated if strict else work) / label
            data.mkdir()
            reference = fixtures / f"n{count}.etf"
            shutil.copyfile(reference, data / "oracle.etf")
            if mode == "beam":
                shutil.copyfile(fixtures / "launch_policy.beam", data / "launch_policy.beam")
            actual = data / (mode + ".etf")
            entry = dict(configuration=configuration, assemblies=assemblies, lane=mode,
                         workers=count, source=digest(worker), probe=digest(project / "Program.cs"),
                         oracle=digest(project / "oracle.escript"), verifier=digest(project / "verify.escript"),
                         images={f.name:digest(f) for f in data.glob("*.beam")}, oracleEtf=digest(reference))
            try:
                result = run([host, folder / "Probe.dll", mode, data], label,
                             dict(env, PATH="", DOTNET_PROCESSOR_COUNT=str(count)), data,
                             f"ok {mode} rows=1040 success=668 stacks=214 async_errors=156 exits=2")
                proof = run([escript, source / "verify.escript", reference, actual, label],
                            "verify-" + label, flags(count), fixtures, f"ok {label} exact=1040")
                entry.update(result=result[0], proof=proof[0])
            except (AssertionError, subprocess.CalledProcessError, subprocess.TimeoutExpired) as error:
                entry["failure"] = str(error)
                failed.append(label)
            if actual.is_file():
                entry["actualEtf"] = digest(actual)
            matrix.append(entry)
            (work / "matrix.json").write_text(json.dumps(matrix, indent=2) + "\n", encoding="utf-8")
    if args.capacity:
        capacity_project = source.parent / "capacity-spawn"
        limit_build = build.copy()
        limit_build[2] = capacity_project / "LimitProbe.csproj"
        limit_build.append("-p:BuildProjectReferences=false")
        run(limit_build, "capacity-build-" + build_type, env, root)
        limit_folder = target / "bin/LimitProbe" / configuration.lower()
        assert digest(limit_folder / "Erlang.Runtime.dll") == assemblies["Erlang.Runtime.dll"]
        mode = "strict" if strict else "managed"
        for count in (1, 2):
            label = mode + f"-capacity-n{count}"
            data = (isolated if strict else work) / label
            data.mkdir()
            reference = fixtures / f"capacity-n{count}.etf"
            if not strict:
                bounded = flags(count)
                bounded["ERL_FLAGS"] += " +P 1024"
                run([escript, capacity_project / "oracle.escript", reference],
                    f"oracle-capacity-{count}", bounded, fixtures, "ok otp capacity=1024 cases=20")
            shutil.copyfile(reference, data / "oracle.etf")
            actual = data / (mode + ".etf")
            entry = dict(configuration=configuration,
                         assemblies={f.name:digest(f) for f in limit_folder.glob("Erlang.*.dll")},
                         lane=mode, workers=count, capacity=3, oracleCapacity=1024,
                         probe=digest(capacity_project / "Program.cs"),
                         oracle=digest(capacity_project / "oracle.escript"),
                         verifier=digest(capacity_project / "verify.escript"), oracleEtf=digest(reference))
            try:
                result = run([host, limit_folder / "LimitProbe.dll", mode, data], label,
                             dict(env, PATH="", DOTNET_PROCESSOR_COUNT=str(count)), data,
                             f"ok {mode} capacity=3 cases=20 aliases=0 sentinel=ok")
                proof = run([escript, capacity_project / "verify.escript", reference, actual, label],
                            "verify-" + label, flags(count), fixtures, f"ok {label} exact=20")
                entry.update(result=result[0], proof=proof[0])
            except (AssertionError, subprocess.CalledProcessError, subprocess.TimeoutExpired) as error:
                entry["failure"] = str(error)
                failed.append(label)
            if actual.is_file():
                entry["actualEtf"] = digest(actual)
            matrix.append(entry)
            (work / "matrix.json").write_text(json.dumps(matrix, indent=2) + "\n", encoding="utf-8")
required = (6 if args.strict else 4) + ((4 if args.strict else 2) if args.capacity else 0)
assert len(matrix) == required
if failed:
    raise SystemExit("Comparisons failed: " + ", ".join(failed))
