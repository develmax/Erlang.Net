"""Run host-initiated erlang dictionary calls using pinned native inputs and complete results."""
from hashlib import sha256
from pathlib import Path
import json
import os
import re
import subprocess
import sys

if not __debug__ or len(sys.argv) != 6:
    raise SystemExit("Usage: python -B run.py DOTNET OTP_ROOT MIXED STRIPPED OUTPUT")
dotnet, otp, mixed, stripped = (Path(p).resolve(strict=True) for p in sys.argv[1:5])
here = Path(__file__).resolve().parent
out = Path(sys.argv[5]).resolve()
out.mkdir(exist_ok=False, parents=True)
assert (otp / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1"
assert (mixed / "Erlang.Runtime.Beam.dll").exists()
assert not (stripped / "Erlang.Runtime.Beam.dll").exists() and not any(stripped.rglob("*.beam"))
env = dict(os.environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="1", DOTNET_NOLOGO="1",
           MSBUILDDISABLENODEREUSE="1", DOTNET_CLI_TELEMETRY_OPTOUT="1")


def digest(file):
    return sha256(file.read_bytes()).hexdigest()


def run(params, path, name, check=True, env=env):
    with (path / (name + ".log")).open("xb") as log:
        result = subprocess.run(params, env=env, cwd=path, stdout=log, stderr=subprocess.STDOUT,
                                timeout=180, check=check)
    return result.returncode


records = {}
for lane, source in (("mixed", mixed), ("strict", stripped)):
    work = out / lane
    work.mkdir()
    run([otp / "bin/escript.exe", here / "capture.escript", work], work, "native")
    expected = digest(work / "expected.etf")
    inputs = digest(work / "input.etf")
    assert inputs == "78ffa042465de315cf3b6a2da97b99c20e40e8cc69c57071d71f8e84111156fd"
    assert expected == "66b46b0e32d606cbfbcd5cd2b541236902aaa477e64d52eca682d97d15fd9236"
    run([dotnet, "build", here / "Probe.csproj", "-m:1", "-c", "Release", "--artifacts-path", work / "build",
         f"-p:RuntimeAssemblies={source}", "-p:NuGetAudit=false", "-p:UseSharedCompilation=false"], work, "build")
    target = work / "build/bin/Probe/release"
    libraries = {p.name: digest(p) for p in sorted(target.glob("Erlang.*.dll"))}
    assert "Erlang.Runtime.dll" in libraries
    assert all(digest(source / key) == value for key, value in libraries.items())
    assert not any(work.rglob("*.beam"))
    if lane == "strict":
        assert "Erlang.Runtime.Beam.dll" not in libraries
    result = run([dotnet, "exec", "--fx-version", "10.0.11", target / "Probe.dll", work, lane],
                 work, "replay", check=False, env=dict(env, PATH=""))
    log = (work / "replay.log").read_text(encoding="utf-8")
    count, differences, info = map(int, re.search(r"calls (\d+) differences (\d+) process_info (\d+)", log).groups())
    # Two snapshots per pair plus 40 additions, 12 updates, a GC, 40 removals and a final clear per order.
    assert count == 1635 and info == 2 * 16 + 3 * (40 + 12 + 1 + 40 + 1)
    failures = {mfa: int(total) for mfa, total in re.findall(r"(?m)^([a-z_]+/\d+) (\d+) first ", log)}
    assert differences == sum(failures.values()) and result == int(differences > 0)
    actual = digest(work / "actual.etf")
    assert (differences == 0) == (actual == expected)
    records[lane] = dict(assemblies=libraries, input=inputs, expected=expected, actual=actual,
                         calls=count, mismatches=failures, processInfoMatches=info)
    print(lane, records[lane]["mismatches"], actual, flush=True)
report = dict(oracle=digest(here / "capture.escript"), worker=digest(here / "Program.cs"), profiles=records)
(out / "dictionary.json").write_bytes((json.dumps(report, indent=2) + "\n").encode())
if any(r["mismatches"] for r in records.values()):
    raise SystemExit("Dictionary differences remain")
