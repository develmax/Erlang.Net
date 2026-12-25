"""Run the fixed selection on a Release Erlang.Tests assembly and verify exact coverage."""
from pathlib import Path
import json
import subprocess
import sys
import tempfile

if len(sys.argv) != 3:
    raise SystemExit("Usage: regression.py RELEASE_DIRECTORY DOTNET")

suite = Path(sys.argv[1]).resolve() / "Erlang.Tests.dll"
selected = Path(__file__).with_name("cases.txt").read_text().splitlines()
isolated = [case for case in selected if "intrinsic-hash-ambient" in case]
others = [case for case in selected if case not in isolated]
if len(selected) != len(set(selected)) or len(isolated) != 1:
    raise SystemExit("Invalid selection")
output = Path(tempfile.mkdtemp(dir="artifacts", prefix="regression-2731-"))
print(output, flush=True)
passed = []
for i, group in enumerate([isolated] + [others[n:n+90] for n in range(0, len(others), 90)]):
    report = output / f"group-{i}.json"
    cmd = [sys.argv[2], suite, "--report", report]
    for case in group:
        cmd.extend(["--case", case])
    with report.with_suffix(".log").open("wb") as log:
        result = subprocess.run(cmd, stdout=log, stderr=subprocess.STDOUT)
    data = json.loads(report.read_bytes())
    names = [row["Name"] for row in data["Tests"] if row["Status"] == "Passed"]
    if result.returncode or sorted(names) != sorted(group):
        raise SystemExit(f"Check {report}")
    passed.extend(names)
if sorted(passed) != sorted(selected):
    raise SystemExit("Coverage mismatch")
print(f"{len(passed)} passed")
