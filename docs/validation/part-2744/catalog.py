"""Run the pinned local Release catalog in disjoint blocks with one assembly set."""
import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import time

if len(sys.argv) != 4:
    raise SystemExit("catalog.py RELEASE_DIRECTORY DOTNET NEW_OUTPUT_DIRECTORY")
release, host, path = [Path(a).resolve() for a in sys.argv[1:]]
path.mkdir(exist_ok=False, parents=True)
temp = path / "tmp"
temp.mkdir()
version = "10.0.11"
env = dict(os.environ, DOTNET_ROOT=str(host.parent), PATH=str(host.parent) + os.pathsep + os.environ["PATH"],
           TMP=str(temp), TEMP=str(temp), DOTNET_NOLOGO="true", DOTNET_CLI_TELEMETRY_OPTOUT="true")
env.pop("DOTNET_PROCESSOR_COUNT", None)


def sha(file):
    return hashlib.sha256(file.read_bytes()).hexdigest()


def hashes():
    return {f.name: sha(f) for f in sorted(release.glob("*.dll"))}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def run(label, params):
    report = path / (label + ".json")
    print(datetime.datetime.now().isoformat(), "run", label, flush=True)
    started = time.perf_counter()
    with (path / (label + ".log")).open("wb") as log:
        result = subprocess.run([host, "exec", "--fx-version", version, release / "Erlang.Tests.dll",
                                 *params, "--report", report],
                                env=env, stdout=log, stderr=subprocess.STDOUT, timeout=7200)
    print("done", label, result.returncode, round(time.perf_counter() - started, 2), flush=True)
    return json.loads(report.read_bytes()), result.returncode


def save():
    (path / "coverage.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")


before = hashes()
catalog, code = run("catalog", ["--list"])
names = {t["Name"]: t["Block"] for t in catalog["Tests"]}
require(code == 0 and catalog["Listed"] and not catalog["Partial"]
        and len(names) == len(catalog["Tests"]) == catalog["SelectedCount"] == catalog["TotalCount"], "catalog")
print("total", len(names), flush=True)
summary = {"Host": version, "Assemblies": before, "Catalog": sha(path / "catalog.json"), "Lanes": {}}
save()
rows = {}
lanes = [("platform", ["compiler", "native", "otp", "ports-distribution", "processes"]),
         ("terms", ["terms"]), ("tooling", ["tooling"])]
for label, blocks in lanes:
    expected = [n for n, b in names.items() if b in blocks]
    report, code = run(label, [item for block in blocks for item in ("--block", block)])
    require(report["Partial"] and not report["ExactCases"] and report["Blocks"] == sorted(blocks), "partition")
    require([t["Name"] for t in report["Tests"]] == expected and report["SelectedCount"] == len(expected)
            and report["TotalCount"] == len(names), "coverage")
    require(not set(expected).intersection(rows), "overlap")
    require(hashes() == before, "changed DLLs")
    rows.update((t["Name"], t) for t in report["Tests"])
    failed = [n for n in expected if rows[n]["Status"] != "Passed"]
    require(report["Failed"] == len(failed) and report["Passed"] + report["Failed"] == len(expected)
            and (code == 0) == (not failed), "failed")
    print(label, report["Passed"], report["Failed"], failed[:10], flush=True)
    summary["Lanes"][label] = {"Blocks": blocks, "Passed": report["Passed"], "Failed": report["Failed"],
                               "Report": sha(path / (label + ".json"))}
    save()
require(rows.keys() == names.keys(), "union")
failed = [n for n in names if rows[n]["Status"] != "Passed"]
file = path / ("failed.json" if failed else "full.json")
file.write_text(json.dumps(dict(Passed=len(names) - len(failed), Failed=len(failed),
                                Tests=[rows[n] for n in names]), indent=2) + "\n", encoding="utf-8")
summary.update({"Total": len(names), "Failed": failed, "Report": sha(file)})
save()
print("failures", len(failed), failed[:10], flush=True)
sys.exit(int(bool(failed)))
