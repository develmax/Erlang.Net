"""Run the fixed selection on a Release Erlang.Tests assembly and verify exact coverage."""
from pathlib import Path
import json
import subprocess
import sys
import tempfile

if len(sys.argv) != 3:
    raise SystemExit("Usage: regression.py RELEASE_DIRECTORY DOTNET")

suite = Path(sys.argv[1]).resolve() / "Erlang.Tests.dll"
selected = []
for filename in ("cases.txt", "storage.txt"):
    selected.extend(Path(__file__).with_name(filename).read_text().splitlines())
if len(selected) != len(set(selected)):
    raise SystemExit("Invalid selection")
output = Path(tempfile.mkdtemp(dir="artifacts", prefix="regression-2734-"))
print(output, flush=True)
passed = []
native = [name for name in selected if "/regex-" in name]
ordinary = [name for name in selected if name not in native]
groups = [ordinary[n:n+90] for n in range(0, len(ordinary), 90)]
for i, group in enumerate(groups + ([native] if native else [])):
    report = output / f"group-{i}.json"
    cmd = [sys.argv[2], suite, "--report", report]
    for case in group:
        cmd.extend(["--case", case])
    with report.with_suffix(".log").open("wb") as log:
        result = subprocess.run(cmd, stdout=log, stderr=subprocess.STDOUT, timeout=600)
    data = json.loads(report.read_bytes())
    names = [row["Name"] for row in data["Tests"] if row["Status"] == "Passed"]
    if result.returncode or sorted(names) != sorted(group):
        raise SystemExit(f"Check {report}")
    passed.extend(names)
if sorted(passed) != sorted(selected):
    raise SystemExit("Coverage mismatch")
print(f"{len(passed)} passed")
