"""Cross-check Part 2748 signatures and raw observations with the integrated captures."""
from collections import Counter
from hashlib import sha256
from pathlib import Path
import json
import sys


def read(path):
    return json.loads(path.read_bytes())


def mfa(row):
    return f"{row['module']}:{row['function']}/{row['arity']}"


if not __debug__ or len(sys.argv) != 3:
    raise SystemExit("Use Python without -O, supply the divergence registry and the complete test report")
part = Path(__file__).resolve().parent
registry = read(Path(sys.argv[1]))
report = read(Path(sys.argv[2]))
tests = {x["Name"]:x["Status"] for x in report["Tests"]}
assert len(tests) == len(report["Tests"]) == report["Passed"] == 11131 and report["Failed"] == 0
fixed = {mfa(row) for row in registry["additional"] if row["fixStatus"].startswith("Fixed ")}
open_additional = {mfa(row) for row in registry["additional"] if row["fixStatus"] == "Open"}
assert len(fixed) == 29 and open_additional == {"erlang:hibernate/0", "erlang:hibernate/3", "lists:seq/2",
                                               "erlang:get_keys/0", "erlang:get_keys/1", "erlang:get/0", "erlang:erase/0"}
assert len(registry["inherited"]) == 24 and all(v["fixStatus"] == "Open" for v in registry["inherited"])
rows = registry["inherited"] + registry["additional"] + registry["observations"]
assert len(rows) == len({mfa(x) for x in rows}) == 74
for row in rows:
    assert tests[row["regression"]] == "Passed"
    assert (part.parents[1] / row["probe"]).is_file()
    assert all(row[key] for key in ("source", "fixStatus", "otp", "erlangNet", "requiredChange",
                                    "verification", "acceptance", "causeOrUnverifiedBoundary"))
life = read(part / "process/results/start-before.json")
assert sum(c["distinctMismatches"] for c in life["captures"]) == life["distinctChangedRows"] == 110
for entry in life["captures"]:
    assert sum(entry["cases"].values()) == sum(entry["groups"].values()) == entry["distinctMismatches"]
    assert entry["beam"] == entry["managed"] == sha256((part / "process/proclife" / entry["file"]).read_bytes()).hexdigest()
    assert set(entry["cases"]).issubset({mfa(row) for row in registry["inherited"]} | fixed)
assert life["oracle"] == sha256((part / "process/proclife/expected.etf").read_bytes()).hexdigest()
profiles = read(part / "process/results/proclife.json")
assert len(profiles) == 6 and all(item["actualEtf"] == item["oracleEtf"] == life["oracle"] for item in profiles)
queue = read(part / "process/results/procqueue.json")
assert not queue["passed"] and queue["rowsPerProfile"] == 192 and len(queue["profiles"]) == 6
for item in queue["profiles"]:
    assert item["differences"] == (0 if item["lane"] == "beam" else 48)
    assert (item["actualEtf"] == item["oracleEtf"]) == (item["differences"] == 0)
raw = read(part / "process/results/raw.json")
assert set(raw) == {"source", "metadata", "dynamic", "dynamic-trace"}
for name, profiles in raw.items():
    assert len(profiles) == 6
    for item in profiles:
        assert item["rows"] == 138 and item["observerFailure"]
        assert item["exact"] == (41 if name == "source" else
                                 138 if name.startswith("dynamic") and item["lane"] == "beam" else 46)
        assert (item["actualEtf"] == item["oracleEtf"]) == (item["exact"] == 138)
        if name == "dynamic-trace":
            assert item["observerFailure"] == "dictionary key 8 has 8 observed homes [0,1,2,3,4,5,6,7]"
            assert item["probe"] == sha256((part / "process/prochib/raw/Program.cs").read_bytes()).hexdigest()
host = read(part / "process/results/dictionary.json")
program = part / "process/dictionary"
assert host["worker"] == sha256((program / "Program.cs").read_bytes()).hexdigest()
assert host["oracle"] == sha256((program / "capture.escript").read_bytes()).hexdigest()
assert set(host["profiles"]) == {"mixed", "strict"}
for sample in host["profiles"].values():
    assert sample["calls"] == 1635 and sample["processInfoMatches"] == 314
    assert sample["mismatches"] == {"get/0": 204, "get_keys/0": 204, "get_keys/1": 195, "erase/0": 7}
    for name in ("input", "actual", "expected"):
        assert sample[name] == sha256((program / (name + ".etf")).read_bytes()).hexdigest()
cycles = read(part / "process/results/long-cycles.json")
for profile, count in (("basic", 15), ("dynamic_call", 18)):
    item = cycles[profile]
    assert item["otp"]["reportedWakeups"] == 100 and item["mixed"]["reportedWakeups"] == count
    assert item["mixed"]["outcome"] == "timeout" and not item["passed"]
graph = read(part / "direct-otp/graph-observations.json")["differences"]
assert len(registry["observations"]) == len(graph) == 14
counts = Counter()
for row in registry["observations"]:
    full = graph[mfa(row).removeprefix("graph:")]
    assert row["differences"] == {name: len(items) for name, items in full.items()}
    counts.update(row["differences"])
    assert all(record["actual"] != record["expected"] for items in full.values() for record in items)
assert counts == {"Managed":50, "Beam":45, "Isolated":50}
print("24 inherited open, 29 additional bounded fixes, 7 additional open, 14 order observations")
