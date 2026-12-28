"""Check the official sharing witness and run the permanent tests on a fixed Release directory."""
from pathlib import Path
from hashlib import sha256
import os
import json
import subprocess
import sys
import re

if len(sys.argv) != 5:
    raise SystemExit("run.py RELEASE_DIRECTORY DOTNET ESCRIPT NEW_OUTPUT_DIRECTORY")
release, host, oracle, work = (Path(a).resolve() for a in sys.argv[1:])
here = Path(__file__).resolve().parent
source = here.parents[3] / "tests/Erlang.Tests/Resources/Beam/queue_custody.erl"
work.mkdir(parents=True, exist_ok=False)
env = dict(os.environ, DOTNET_PROCESSOR_COUNT="2", DOTNET_ROOT=str(host.parent),
           PATH=str(host.parent) + os.pathsep + os.environ["PATH"], DOTNET_NOLOGO="true")


def run(*args):
    subprocess.run(args, check=True, env=env, timeout=300)


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def bindings():
    return {p.name: digest(p) for p in sorted(release.glob("*.dll"))}


def require(value, message):
    if not value:
        raise ValueError(message)


before = bindings()
run(oracle.with_name("erlc.exe"), "+deterministic", "-o", work, source)
image = work / "queue_custody.beam"
require(image.read_bytes() == source.with_suffix(".beam").read_bytes(), "different image")
run(oracle, here / "oracle.escript", work, work / "reference.txt")
expected = (work / "reference.txt").read_text(encoding="ascii").strip()
require(expected == "{true,true,true,true,true,true}", "unexpected OTP identity")
tests = release / "Erlang.Tests.dll"
with (work / "catalog.log").open("wb") as log:
    subprocess.run([host, tests, "--list", "--report", work / "catalog.json"],
                   check=True, env=env, timeout=90, stdout=log)
catalog = json.loads((work / "catalog.json").read_bytes())
cases = [t["Name"] for t in catalog["Tests"] if re.search(
    r"queue/|mfa/queue:|/known-nodes/|queue-custody|/queue-|/known-node", t["Name"], re.I)]
for name in ("runtime/queue/core/shared-payload-and-tails-after-collection",
             "runtime/known-nodes/immutable-local-name-discovery",
             "oracle/compiled-module/queue/core/ordering"):
    require(cases.count(name) == 1, name)
run(host, tests, *(value for name in cases for value in ("--case", name)), "--report", work / "selected.json")
checks = json.loads((work / "selected.json").read_bytes())
require(checks["Passed"] == len(cases) and checks["Failed"] == 0 and
        [t["Name"] for t in checks["Tests"] if t["Status"] == "Passed"] == cases, "selected coverage")

run(host, "build", here / "Probe.csproj", "-m:1", "-c", "Release", "-p:NuGetAudit=false",
    "-p:ReleaseDirectory=" + str(release), "--artifacts-path", work / "build")
probe = work / "build/bin/Probe/release/Probe"
with (work / "measure.log").open("wb") as log:
    subprocess.run([host, "exec", "--runtimeconfig", probe.with_suffix(".runtimeconfig.json"),
                    "--depsfile", release / "Erlang.Tests.deps.json", probe.with_suffix(".dll"),
                    "32", "128", "256", "512", "1024"], check=True, env=env, timeout=300, stdout=log)
samples = []
for line in (work / "measure.log").read_text().splitlines():
    length, wall, cpu, allocated, csharp = line.split()
    samples.append(dict(elements=int(length), wallMs=float(wall.replace(",", ".")),
                        cpuMs=float(cpu.replace(",", ".")), clrAllocatedBytes=int(allocated), source=csharp))
require([s["elements"] for s in samples] == [32, 128, 256, 512, 1024], "measurement coverage")
require(bindings() == before, "changed Release directory")
results = dict(oracle=expected, fixture=digest(image), tests=checks["Passed"],
               release=before, measurements=samples)
(work / "results.json").write_bytes((json.dumps(results, indent=2) + "\n").encode())
print("Passed", results["tests"], "OTP", expected, "1024 items", samples[-1])
