"""Replay the local lifecycle matrix against a fresh OTP 29.2.1 installation."""
import json
from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parent
legacy = root.parent / "part-2717"
work = Path("artifacts/proc-lib-lookup")
work.mkdir(parents=True, exist_ok=True)
escript, release, host = map(Path, sys.argv[1:])
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
subprocess.run([sys.executable, legacy / "replay.py", release, host], check=True)
probe = Path("artifacts/proc-lib-report-replay/bin/Release/net10.0/ReportProbe")
for source, size, reports in [
    (Path("tests/Erlang.Tests/Resources/ProcLibLifecycle/crash.escript"), 28, 24),
    (root / "more.escript", 10, 10),
    (root.parent / "part-2719/repeat.escript", 24, 24),
]:
    cases = work / (source.stem + ".etf")
    oracle = work / (source.stem + "-reports.etf")
    result = work / (source.stem + ".json")
    subprocess.run([escript, source, cases], check=True, stdout=subprocess.DEVNULL)
    subprocess.run([escript, legacy / "reports.escript", cases, oracle], check=True)
    subprocess.run([host, "exec", "--runtimeconfig", probe.with_suffix(".runtimeconfig.json"),
                    "--depsfile", release / "Erlang.Tests.deps.json", probe.with_suffix(".dll"),
                    cases, oracle, result], check=True)
    rows = json.loads(result.read_bytes())
    if len(rows) != size or sum(bool(row["fields"]) for row in rows) != reports:
        raise SystemExit(f"Unexpected coverage in {result}")
    for index, row in enumerate(rows):
        diff = [field for field in row["fields"] if not field["equal"]]
        if not row["layout"] or not row["exitMatches"] or diff:
            raise SystemExit(f"{result} case {index}: {row}")
    print(f"{source.name}: {size} exits, {reports} reports matched", flush=True)
