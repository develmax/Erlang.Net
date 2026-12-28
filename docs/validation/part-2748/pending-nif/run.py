"""Compare failed opens with distinct current and pending source code generations."""
from hashlib import sha256
from pathlib import Path
import json
import os
import shutil
import subprocess
import sys


def digest(p):
    return sha256(p.read_bytes()).hexdigest()


def run(args, cwd):
    result = subprocess.run(args, cwd=cwd, env=env, timeout=90, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if result.returncode:
        print(result.stdout.decode(errors="replace"))
        raise RuntimeError("Child process failed")
    return result.stdout


if len(sys.argv) != 5:
    raise SystemExit("run.py DOTNET ESCRIPT MIXED_RELEASE OUTPUT")
host, escript, release, work = [Path(p).resolve() for p in sys.argv[1:]]
source = Path(__file__).resolve().parent
env = dict(os.environ, ERL_FLAGS="+S 1:1 +SDcpu 1 +SDio 1", DOTNET_ROOT=str(host.parent),
           DOTNET_PROCESSOR_COUNT="2", DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="true")
work.mkdir(parents=True, exist_ok=False)
build = work / "driver"
build.mkdir()
for part in ["Program.cs", "PendingName.csproj"]:
    shutil.copyfile(source / part, build / part)
output = build / "out"
run([host, "build", "-c", "Release", "-m:1", "-o", output, "-p:UseSharedCompilation=false",
     "-p:NuGetAudit=false", "-p:Release=" + str(release)], build)
dependencies = {f.name: digest(f) for f in sorted(output.glob("Erlang.*.dll"))}
if not dependencies or "Erlang.Runtime.Beam.dll" not in dependencies:
    raise ValueError("Expected a mixed Release")
for f, expected in dependencies.items():
    if digest(release / f) != expected:
        raise ValueError("Changed runtime file " + f)
cases = []
for workers in (1, 2):
    for choice in ("false", "true"):
        case = work / (choice + "-" + str(workers))
        case.mkdir()
        env["ERL_FLAGS"] = f"+S {workers}:{workers} +SDcpu 1 +SDio 1"
        run([escript, source / "capture.escript", source.as_posix(), case.as_posix(), choice], case)
        if not (case / "first.beam").is_file() or (case / "first.beam").is_symlink():
            raise ValueError("Missing caller")
        run([host, "exec", "--fx-version", "10.0.11", output / "PendingName.dll", choice], case)
        evidence = {p.name: digest(p) for p in sorted(case.glob("*")) if p.suffix in (".beam", ".etf")}
        if evidence["expected.etf"] != evidence["actual.etf"]:
            raise ValueError("Different complete error terms or generation markers in " + case.name)
        cases.append(dict(publish=choice == "true", otpSchedulers=workers, phases=4, attempts=12, hashes=evidence))
        print(case.name, "ok all four complete terms")
record = dict(otp="29.2.1", dependencies=dependencies, cases=cases, nativeLibraryExecuted=False,
              scope="Two failed opens and one malformed argument in each phase. The existing image file cannot be a directory.")
(work / "results.json").write_bytes((json.dumps(record, indent=2) + "\n").encode())
