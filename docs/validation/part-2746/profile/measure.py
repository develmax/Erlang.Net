"""Use a fresh CLR per trial and bind the loaded assemblies and output to the exact fixture."""
from hashlib import sha256
from pathlib import Path
from statistics import median
import json
import os
import subprocess
import sys

here = Path(__file__).resolve().parent
host, current, out, *original = (Path(p).resolve() for p in sys.argv[1:])
out.mkdir(exist_ok=False, parents=True)
env = dict(os.environ, DOTNET_ROOT=str(host.parent), PATH=str(host.parent) + os.pathsep + os.environ["PATH"])
env.pop("DOTNET_PROCESSOR_COUNT", None)
modes = ["Managed", "Beam", "BeamGraph", "BeamUtils", "BeamGraph", "BeamUtils"]
fixture = "626E270E80D760193B43815F607B72DF0A5CFE9167FAAC15A87F0CCAE3EDF864"


def digest(path):
    return sha256(path.read_bytes()).hexdigest().upper()


def execute(name, *args):
    log = out / (name + ".log")
    with log.open("wb") as stream:
        subprocess.run([host, *args], env=env, stdout=stream, stderr=subprocess.STDOUT,
                       check=True, timeout=240)
    return log.read_text(encoding="utf-8-sig").splitlines()


def measure(phase, n):
    path = roots[phase]
    rows = execute(phase + str(n), probe, path, *modes)
    cpu, cores, label, value = rows[0].split()
    if (cpu, label, value) != ("cpus", "input", fixture):
        raise ValueError(rows[0])
    samples = []
    for mode, line in zip(modes, rows[1:7], strict=True):
        _, name, wall, cpu, size, peak = line.split()
        if mode != name:
            raise ValueError(line)
        samples.append(dict(mode=mode, elapsedMs=float(wall), cpuMs=float(cpu),
                            allocatedBytes=int(size), processPeakBytes=int(peak)))
    dll = dict(r.split() for r in rows[7:])
    if not {"Erlang.Runtime", "Erlang.Runtime.Beam", "Erlang.Tests"} <= dll.keys():
        raise ValueError("missing assemblies")
    if any(digest(path / (name + ".dll")) != check for name, check in dll.items()):
        raise ValueError("unexpected assembly")
    print(n, phase, [s["elapsedMs"] for s in samples], flush=True)
    return dict(phase=phase, processors=int(cores), assemblies=dll, calls=samples)


execute("build", "build", here, "-m:1", "-c", "Release", "-p:NuGetAudit=false", "--artifacts-path", out / "build")
probe = out / "build/bin/Probe/release/Probe.dll"
roots = {"current": current}
order = ["current", "current"]
if original:
    roots["earlier"], = original
    order = ["earlier", *order, "earlier"]
trials = [measure(phase, n) for n, phase in enumerate(order, start=1)]
summary = {}
for phase in roots:
    pairs = [t["calls"][i:i+2] for t in trials if t["phase"] == phase for i in (2, 4)]
    summary[phase] = {metric: median(a[metric] + b[metric] for a, b in pairs)
                      for metric in ["elapsedMs", "cpuMs", "allocatedBytes"]}
evidence = dict(fixture=fixture, probe=digest(probe), trials=trials, medianMixedPair=summary)
(out / "results.json").write_bytes((json.dumps(evidence, indent=2) + "\n").encode())
print(summary)
