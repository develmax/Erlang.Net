"""Replay an entire failed catalog lane and verify the disjoint union against the original Release assemblies."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

groups = {"platform": ["compiler", "native", "otp", "ports-distribution", "processes"],
          "terms": ["terms"], "tooling": ["tooling"]}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(path, data):
    with path.open("x", encoding="utf-8", newline="\n") as file:
        json.dump(data, file, indent=2)
        file.write("\n")


def read(path):
    return json.loads(path.read_bytes())


def verify_release():
    actual = {p.name: digest(p) for p in sorted(release.glob("*.dll"))}
    require(actual and actual == original["Assemblies"], "Release changed")


def checked_rows(name, file, code):
    data = read(file)
    expected = [n for n, block in names.items() if block in groups[name]]
    require(data["Partial"] and not data["ExactCases"] and data["Blocks"] == sorted(groups[name]), name)
    require([t["Name"] for t in data["Tests"]] == expected and data["SelectedCount"] == len(expected)
            and data["TotalCount"] == len(names), "Incomplete catalog partition")
    failures = [t["Name"] for t in data["Tests"] if t["Status"] != "Passed"]
    require(len(failures) == data["Failed"] and data["Passed"] == len(expected) - len(failures)
            and (code == 0) == (not failures), "Outcome mismatch")
    row = dict(Blocks=groups[name], Passed=data["Passed"], Failed=len(failures), Report=digest(file))
    return row, failures, data["Tests"]


def run_lane(key):
    original_lane = original["Lanes"][key]
    source = first / (key + ".json")
    parent, failed, _ = checked_rows(key, source, 1)
    require(failed and parent == original_lane, "Expected complete, failed first partition")
    print("Retrying", key, parent, flush=True)
    tmp = target / ("tmp-" + key)
    tmp.mkdir(parents=True)
    env = dict(os.environ, DOTNET_ROOT=str(host.parent), PATH=str(host.parent) + os.pathsep + os.environ["PATH"],
               TMP=str(tmp), TEMP=str(tmp), DOTNET_NOLOGO="true", DOTNET_CLI_TELEMETRY_OPTOUT="true")
    env.pop("DOTNET_PROCESSOR_COUNT", None)
    args = [host, "exec", "--fx-version", original["Host"], release / "Erlang.Tests.dll"]
    for name, params in [("catalog-" + key, ["--list"]), (key, [a for b in groups[key] for a in ("--block", b)])]:
        dest = target / (name + ".json")
        with (target / (name + ".log")).open("xb") as log:
            result = subprocess.run([*args, *params, "--report", dest], stdout=log, stderr=subprocess.STDOUT,
                                    env=env, timeout=7200)
        verify_release()
        if name != key:
            require(result.returncode == 0 and digest(dest) == original["Catalog"], "Changed catalog")
            continue
        row, failed, _ = checked_rows(key, dest, result.returncode)
        write(target / (key + "-receipt.json"), dict(Assemblies=original["Assemblies"], Catalog=original["Catalog"],
                                                   First=parent, Replay=row, Failed=failed, Exit=result.returncode))
        print("Complete", key, row, failed)
        return result.returncode


def combine():
    require(set(original["Lanes"]) == groups.keys(), "Await complete first run")
    require(original["Total"] == len(names) and original["Report"] == digest(first / "failed.json"), "First report")
    by_name = {}
    summary = {k: original[k] for k in ("Host", "Assemblies", "Catalog")}
    summary.update(Lanes={}, Replayed=[], Initial=original["Report"])
    for key, lane in original["Lanes"].items():
        row, failed, tests = checked_rows(key, first / (key + ".json"), int(bool(lane["Failed"])))
        require(row == lane, "First partition changed")
        if failed:
            receipt = read(target / (key + "-receipt.json"))
            require(receipt["First"] == row and receipt["Catalog"] == original["Catalog"]
                    and receipt["Assemblies"] == original["Assemblies"] and receipt["Exit"] == 0, "Receipt mismatch")
            row, failed, tests = checked_rows(key, target / (key + ".json"), receipt["Exit"])
            require(row == receipt["Replay"] and not failed, "Replay not green")
            summary["Replayed"].append(key)
        summary["Lanes"][key] = row
        for t in tests:
            require(t["Name"] not in by_name and t["Status"] == "Passed", "Duplicate or failed case")
            by_name[t["Name"]] = t
    require(by_name.keys() == names.keys(), "Incomplete union")
    verify_release()
    output = target / "full.json"
    write(output, dict(Passed=len(names), Failed=0, Tests=[by_name[n] for n in names]))
    summary.update(Total=len(names), Failed=[], Report=digest(output))
    write(target / "coverage.json", summary)
    print("Passed", len(names), summary["Report"])


if len(sys.argv) != 6:
    raise SystemExit("replay.py RELEASE DOTNET FIRST_CATALOG OUTPUT platform|terms|tooling|combine")
release, host, first, target = [Path(s).resolve() for s in sys.argv[1:5]]
action = sys.argv[5]
original = read(first / "coverage.json")
catalog = read(first / "catalog.json")
require(original["Host"] == "10.0.11" and digest(first / "catalog.json") == original["Catalog"], "Catalog mismatch")
names = {t["Name"]: t["Block"] for t in catalog["Tests"]}
require(catalog["Listed"] and not catalog["Partial"]
        and len(names) == len(catalog["Tests"]) == catalog["SelectedCount"] == catalog["TotalCount"], "Catalog")
verify_release()
if action == "combine":
    combine()
else:
    sys.exit(run_lane(action))
