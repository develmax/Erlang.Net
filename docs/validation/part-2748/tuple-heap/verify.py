"""Validate the local checkpoint independently of the current GitHub checks."""
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path
from statistics import median
import sys

from matrix import summarize
from sources import plan_names, source_manifest


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
BEFORE = HERE.parent / "ci-windows/gate"


def digest(file):
    return sha256(file.read_bytes()).hexdigest()


def json_digest(file):
    # These two legacy JSON paths follow the checkout's line-ending policy.
    return sha256(file.read_bytes().replace(b"\r\n", b"\n")).hexdigest()


def read(path):
    return json.loads((HERE / path).read_bytes())


def passed(path, expected):
    suite = read(path)
    assert suite["Passed"] == expected == len(suite["Tests"]) and not suite["Failed"]
    assert all(row["Status"] == "Passed" for row in suite["Tests"])
    names = [t["Name"] for t in suite["Tests"]]
    assert len(set(names)) == expected
    return names


def catalog():
    prior = passed(BEFORE / "full.json", 11135)
    latest = passed("full.json", 11141)
    added = [name for name in latest if name.startswith("runtime/heap/tuple-")]
    assert len(added) == 6 and [name for name in latest if name not in added] == prior
    assert set(added) <= set(passed("focused.json", 170))
    record = read("coverage.json")
    assert record["Host"] == "10.0.11" and len(record["Assemblies"]) == 29
    assert record["Total"] == len(latest) and not record["Failed"]
    assert digest(HERE / "full.json") == record["Report"]
    data = (HERE / "full.json").read_bytes()
    assert b"\r" not in data and sha256(data.replace(b"\n", b"\r\n")).hexdigest() == record["RawReport"]
    assert {k: v["Passed"] for k, v in record["Lanes"].items()} == dict(platform=8119, terms=1724, tooling=1298)
    assert all(v["Failed"] == 0 for v in record["Lanes"].values())
    return set(latest), record["Assemblies"]


def observations(release):
    data = summarize()
    assert data == read("matrix.json")
    assert data["allLimits"]["killedBeforeReady"] == 3450 and data["allLimits"]["killedAfterReady"] == 41
    record = read("run.json")
    assert record["reference"] == "OTP-29.2.1" and record["erts"] == "17.1.4"
    assert record["candidateSource"] == read("census.json")["ProductionSourceTree"]
    location = record["nativeGc"]
    assert location["case"] == "sourceLocation146" and location["passed"]
    sizes = (4, 16, 64, 127, 233, 256, 512)
    routes = ("direct", "dynamic", "list")
    observed = record["aliases"]
    assert observed["candidate"] == [
        dict(route=route, size=size, observed="ok") for route in routes for size in sizes
    ]
    assert observed["published"] == [
        dict(route=route, size=4, observed="badmatch false", stoppedAfterFirstFailure=True) for route in routes
    ]
    # OTP specializes the private invoke/5 in the original image.
    # A second deterministic build exports it to exercise apply_last.
    images = read("dispatch/images.json")
    assert images["original"] == record["fixtureDigests"]["tuple_alias.beam"]
    route_log = (HERE / "dispatch/disasm.txt").read_text().splitlines()
    assert sum("{invoke,[{call_ext_only,3,{extfunc,erlang,make_tuple,3}}]}" in row for row in route_log) == 1
    assert sum("{invoke,[{apply_last,3,0}]}" in row for row in route_log) == 1
    assert (HERE / "dispatch/otp.txt").read_text().strip() == "21 cases pass"
    candidate = (HERE / "dispatch/candidate.txt").read_text().splitlines()
    assert [row.split()[:3] for row in candidate] == [[r, str(n), "OK"] for r in routes for n in sizes]
    published = (HERE / "dispatch/published.txt").read_text().splitlines()
    assert len(published) == 3
    for row, mode in zip(published, routes):
        assert row.startswith(f"{mode} 4 failed ") and "badmatch,false" in row
    stack = record["stack"]
    assert stack["intermediate"]["report"]["Differences"] == ["tail", "tail_frame"]
    assert [pair[1] for pair in stack["intermediate"]["positions"]] == [2, 3, 6, 3]
    for key, assemblies in (("published", read(BEFORE / "coverage.json")["Assemblies"]), ("candidate", release)):
        case = stack[key]
        assert [pair[1] for pair in case["positions"]] == [2, 2, 2, 3]
        assert case["report"]["ByteExact"] and case["report"]["Failed"] == 0
        for name in ("Erlang.Runtime", "Erlang.Runtime.Beam"):
            assert case["report"]["Assemblies"][name].lower() == assemblies[name + ".dll"]
    return record


def ownership(release):
    for test, count in (("storage", 34), ("trim", 44)):
        rows = (HERE / (test + ".txt")).read_text(encoding="utf-8").splitlines()
        assert rows[-1] == f"SUMMARY {count}/{count} cleared every span"
        assert all("FAILED" not in line for line in rows)
        if test == "storage":
            full = [x for x in rows if x.startswith("process_full ")]
            split = [x for x in rows if x.startswith("process_extension ")]
            assert len(full) == len(split) == 2
            assert all("Fragment80=False after80=376 peak=(True, 752," in x for x in full)
            assert all("Fragment80=True after80=376 peak=(True, 832," in x for x in split)
            assert all(" after130=376 free=86 " in x for x in split + full)
            pressure = [x for x in rows if x.startswith("pressure_")]
            assert len(pressure) == 4 and all("cost=17" in x and "after82=376 " in x for x in pressure)
        else:
            checks = [x.split()[0] for x in rows if x.endswith(" PASS")]
            expected = {f"{op}_{kind}" for op in ("absorb", "shrink", "shared")
                        for kind in ("copy", "borrow", "pin_header", "pin_view", "numeric", "pin_ref", "reference")}
            expected.add("shared_strict")
            assert Counter(checks) == {name: 2 for name in expected}
            for name in expected:
                trimmed = name.endswith(("_reference", "_copy"))
                seen = [x for x in rows if x.startswith(name + " trim=")]
                assert len(seen) == 2 and all(f"trim={trimmed} " in x for x in seen)
    a = read("allocation.json")
    both = a["assemblies"]
    assert both["perCell"].keys() == both["candidate"].keys()
    core = "Erlang.Runtime.dll"
    assert [k for k in both["perCell"] if both["perCell"][k] != both["candidate"][k]] == [core]
    assert both["candidate"][core] == release[core]
    for version in both:
        runs = [row for row in a["bytes"] if row["release"] == version]
        assert {r["trial"] for r in runs} == {0, 1, 2} and len(runs) == 3
        assert median(r["allocated"]["2048"] for r in runs) == a["medianAt2048"][version]
    assert a["medianAt2048"]["candidate"] < a["medianAt2048"]["perCell"]

def verify_envelopes(previous, fresh):
    """Count byte differences, checking the three local fun fields that can differ."""
    import re

    def fields(data):
        result = {}
        names = set()
        for ordinal, match in enumerate(re.finditer(rb"capture_escript__escript__\d+__\d+__\d+__\d+", data), 1):
            start = match.start() - 32
            module = match.group()
            assert len(module) == 51
            names.add(module)
            block = data[start:start + 118]
            assert block[:5] == bytes([112, 0, 0, 0, 117])
            assert block[5] == (0 if ordinal == 2 else 1)
            assert int.from_bytes(block[22:26], "big") == ordinal
            assert block[26:32] == bytes([0, 0, 0, 0, 119, 51])
            assert block[32:83] == module
            assert block[83:86] == bytes([97, ordinal, 98])
            assert block[90:] == b"Xw\rnonode@nohost" + bytes(12)
            result[start] = (start + 6, start + 32, start + 86)
        assert len(result) == 3 and len(names) == 1
        return result

    assert len(previous) == len(fresh) == 3193036
    positions = fields(previous)
    assert positions == fields(fresh)
    allowed = set()
    for uniq, name, old in positions.values():
        for offset, width in ((uniq, 16), (name, 51), (old, 4)):
            allowed.update(range(offset, offset + width))
    different = {i for i, (x, y) in enumerate(zip(previous, fresh)) if x != y}
    assert different and different <= allowed
    return dict(numberOfBytes=len(fresh), differingBytes=len(different), localFunStarts=list(positions))


def utilities(release, record):
    from zipfile import ZipFile

    measurements = read("core.json")
    assert measurements["sourceTree"] == record["candidateSource"]
    assert len(measurements["stripped"]) == 6 and "Erlang.Runtime.Beam.dll" not in measurements["stripped"]
    for value in measurements["summary"].values():
        assert value == dict(calls=24176, traces=10742)
    for script in measurements["programs"].values():
        for key, libs in script["assemblies"].items():
            expected = release if key == "ordinary" else measurements["stripped"]
            assert all(libs[k] == v for k, v in expected.items() if k in libs)
            if key == "stripped":
                assert "Erlang.Runtime.Beam.dll" not in libs
        for module in script["modules"].values():
            assert set(module["profiles"]) == {"original", "managed", "isolated"}
            for row in module["profiles"].values():
                assert row["passed"] == row["total"] and row["traces"] == row["exceptions"]
    proof = read("cerl.json")
    assert set(proof) == {"first", "second", "reference"}
    with ZipFile(HERE / "cerl.zip") as archive:
        baseline = archive.read("reference.etf")
        assert sha256(baseline).hexdigest() == read("../core-utilities/integrated.json")["modules"]["cerl"]["inputFiles"]["cerl.etf"]
        for key, result in proof.items():
            content = archive.read(key + ".etf")
            assert sha256(content).hexdigest() == result["sha256"]
            if key != "reference":
                assert verify_envelopes(baseline, content) == result["comparison"]
            assert set(result["drivers"]) == {"Managed", "Beam", "Isolated"}
            for data in result["drivers"].values():
                assert data["calls"] == data["passed"] == 12572 and data["traces"] == 6258
    io = read("io.json")
    assert set(io) == {"linked", "pure"}
    with ZipFile(HERE / "io.zip") as archive:
        entries = {f"{group}/{name}.json" for group in io for name in io[group]}
        assert len(entries) == len(archive.namelist()) == 17 and set(archive.namelist()) == entries
        for group, count in (("linked", 9), ("pure", 8)):
            assert len(io[group]) == count
            for name, proof in io[group].items():
                raw = archive.read(f"{group}/{name}.json")
                assert sha256(raw).hexdigest() == proof["report"]
                io_case(json.loads(raw), group, name, proof, release, measurements["stripped"])


def io_case(result, group, name, proof, release, stripped):
    legacy = Path("../io/results") / ("pure" if group == "pure" else "") / (name + ".json")
    assert json_digest(HERE / legacy) == proof["historical"]
    prior = read(legacy)
    inputs = proof["libraries"]
    assert "Erlang.Runtime.dll" in inputs
    if name == "rand-local":
        assert group == "linked"
        for key in inputs:
            assert key.endswith(".dll") and result[key] == inputs[key] == release[key]
            prior[key] = inputs[key]
        assert result["Managed.etf"] == result["Beam.etf"] == result["rand_guest.etf"] == proof["oracle"]
    else:
        assert result["inputs"] == inputs and set(prior["inputs"]) == set(inputs)
        assert sorted(result["routes"]) == proof["routes"]
        if group == "linked":
            assert "Erlang.Runtime.Beam.dll" in inputs
            for key, value in inputs.items():
                if key == "Erlang.Runtime.Bundle.deps.json":
                    assert value == prior["inputs"][key]
                else:
                    assert value == release[key]
        else:
            expected = set(stripped)
            if name in ("zlib", "rand"):
                expected.remove("Erlang.Otp.Kernel.dll")
            assert set(inputs) == expected and proof["routes"] == ["Pure"]
        prior["inputs"] = inputs
    if name == "filelib":
        assert result["fixtures"]["host"] == proof["host"]
        prior["fixtures"]["host"] = proof["host"]
        for route, row in result["routes"].items():
            assert row["host"]["sha256"] == proof["host"]
            assert row["live"]["total"] == proof["live"] == 485 and row["live"]["failures"] == 0
            old = prior["routes"][route]
            old["host"]["sha256"] = proof["host"]
            if "official" in row:
                for timer in ("processCpuMs", "elapsedMs"):
                    values = row["official"][timer]
                    assert values.keys() == old["official"][timer].keys()
                    assert all(isinstance(ms, int) and ms >= 0 for ms in values.values())
                    old["official"][timer] = values
    assert result == prior


def integrated(tests, release, record):
    windows = read("windows.json")
    assert windows["portableDelete"] and windows["exit"] == 0
    assert windows["review"]["Passed"]
    for key, count in (("managed", 123), ("original", 124)):
        row = windows["checks"][key]
        assert row["summary"]["Passed"] and int(row["summary"]["Cases"]) == count
        assert row["receipt"] == dict(Passed=True, WholePrimaryScenarios=21, CompleteErrorStacksEqual=True)
        assert row["summary"]["RuntimeSha256"].lower() == windows["runtime"]
    assert {r["Type"] for r in windows["transfer"] if r["Passed"]} == {"set", "bag", "duplicate_bag"}
    direct = read("direct.json")
    assert direct["sourceTree"] == record["candidateSource"]
    assert direct["files"] == 117 and direct["modules"] == 113 and direct["exports"] == 447
    assert direct["unchangedBodies"] == 111 and len(direct["inputs"]) == 16
    assert "Erlang.Runtime.Beam.dll" not in direct["assemblies"]["stripped"]
    assert direct["testSelection"]["passed"] == 128 and direct["testSelection"]["defined"] == len(tests)
    assert set(direct["testSelection"]["names"]) <= tests
    for name in ("Managed", "Beam", "Isolated"):
        counters = Counter()
        for group, item in direct["groups"].items():
            result = item["profiles"][name]
            assert result["passed"] == result["total"] and result["ManagedOnly"] == (name != "Beam")
            if group == "monitorNodes" or group.startswith("list"):
                continue
            counters.update(calls=result["total"], passed=result["passed"],
                            exceptions=result["exceptions"], stacks=result["traces"])
        assert counters == direct["generatedGroupsOnly"][name]
        assert counters == dict(calls=32792, passed=32792, exceptions=8441, stacks=8441)
        ambient = direct["ambient"][name]
        assert len(ambient["functions"]) == 14
        assert sum(ambient["functions"].values()) == ambient["failures"] == (45 if name == "Beam" else 50)
    report = read("inventory.json")
    prior = read(BEFORE / "inventory.json")
    assert report["capture"] == prior["capture"] and report["totals"] == prior["totals"]
    assert report["strictStartup"] == prior["strictStartup"] and len(report["strictStartup"]["modules"]) == 184
    for file, value in report["verifiedDependencies"].items():
        assert value == release[file]


def current(tests, record):
    assert source_manifest(ROOT, plan_names(HERE)) == read("bindings.json")
    assert json_digest(ROOT / "docs/remaining-work/otp-runtime-inventory.json") == read("inventory.json")["inventory"]
    for name, value in record["fixtureDigests"].items():
        assert digest(ROOT / "tests/Erlang.Tests/Resources/Beam" / name) == value
    source = (ROOT / "tests/Erlang.Tests/Resources/Beam/tuple_alias.erl").read_bytes()
    exported = source.replace(b"export([run/3])", b"export([run/3,invoke/5])")
    assert source != exported and sha256(exported).hexdigest() == read("dispatch/images.json")["exportedSource"]
    registry = json.loads((ROOT / "docs/remaining-work/divergences.json").read_bytes())
    all_cases = registry["inherited"] + registry["additional"] + registry["observations"]
    assert len({(r["module"], r["function"], r["arity"]) for r in all_cases}) == len(all_cases) == 79
    assert all((ROOT / "docs" / row["probe"]).is_file() and row["regression"] in tests for row in all_cases)
    assert len(registry["inherited"]) == 24 and all(r["fixStatus"] == "Open" for r in registry["inherited"])
    assert len(registry["observations"]) == 14 and len(registry["additional"]) == 41
    assert sum(r["fixStatus"].startswith("Fixed ") for r in registry["additional"]) == 31
    assert sum(r["fixStatus"] == "Open" for r in registry["additional"]) == 10
    for row in registry["inherited"]:
        if "tupleFollowUp" in row:
            assert row["tupleFollowUp"]["regression"] in tests


if __name__ == "__main__":
    if not __debug__ or sys.argv[1:] not in ([], ["--source"]):
        raise SystemExit("Run without -O. Use --source on the matching checkout.")
    names, assemblies = catalog()
    observation = observations(assemblies)
    ownership(assemblies)
    integrated(names, assemblies, observation)
    utilities(assemblies, observation)
    if "--source" in sys.argv:
        current(names, observation)
    print("Verified 11,141 Release results, 16,978 ordinary and limited observations, and 78 storage controls.")
