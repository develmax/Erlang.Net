"""Compare ETS order and local time conversion on a rebuilt Release. Baseline deltas are optional."""
from collections import Counter
from pathlib import Path
from hashlib import sha256
import sys
import subprocess
import os
import json

here = Path(__file__).resolve().parent
repo = here.parents[3]
host, escript, release, out, *earlier = (Path(x).resolve() for x in sys.argv[1:])
out.mkdir(parents=True, exist_ok=False)
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="2",
           PATH=str(host.parent) + os.pathsep + os.environ["PATH"])


def run(*args):
    subprocess.run(args, check=True, cwd=repo, env=env, timeout=120)


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def compare(name, binary):
    build = out / name
    run(host, "build", here / "Operations.csproj", "-c", "Release", "-m:1", "-p:NuGetAudit=false",
        "-p:ReleaseDirectory=" + str(binary), "--artifacts-path", build)
    folder = build / "bin/Operations/release"
    hashes = {a.name: digest(a) for a in folder.glob("Erlang.*.dll")}
    if "Erlang.Runtime.dll" not in hashes or any(digest(binary / f) != v for f, v in hashes.items()):
        raise ValueError("stale assembly")
    rows = build / "rows.json"
    run(host, folder / "Operations.dll", ets, clock, rows)
    data = json.loads(rows.read_bytes())
    count = Counter(d["Mfa"] for d in data)
    failed = [d for d in data if not d["Match"]]
    if len(data) != 358 or len([d for d in data if d["Table"]]) != 328:
        raise ValueError("missing observations")
    diffs = Counter(d["Mfa"] for d in failed)
    print(name, len(data), diffs)
    evidence = dict(assemblies=hashes, observations=digest(rows), queries=count, mismatches=diffs,
                    first={k: next(d for d in failed if d["Mfa"] == k) for k in diffs})
    return data, evidence


version = (escript.parents[1] / "releases/29/OTP_VERSION").read_text().strip()
if version != "29.2.1":
    raise ValueError(version)
clock = out / "clock.etf"
ets = out / "ets.etf"
run(escript, here / "clock.escript", clock)
run(escript, repo / "tools/Validation/Erlang.DigraphCompatibility/ets-order.escript", ets)
if digest(ets) != digest(repo / "tests/Erlang.Tests/Resources/Beam/ets_traversal_order.etf"):
    raise ValueError("ETS fixture changed")
result = dict(otp=version, clock=digest(clock), ets=digest(ets))
latest, result["current"] = compare("current", release)
if earlier:
    parent, = earlier
    old, result["previous"] = compare("previous", parent)
    for before, after in zip(old, latest, strict=True):
        for field in ("Mfa", "Table", "Input", "Expected"):
            if before[field] != after[field]:
                raise ValueError("inputs changed")
(out / "results.json").write_bytes((json.dumps(result, indent=2) + "\n").encode())
if result["current"]["mismatches"]:
    raise ValueError("unresolved differences")
