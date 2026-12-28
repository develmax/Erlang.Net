"""Check Part 2749 results offline. Add --source in the matching checkout."""
from hashlib import sha256
import json
from pathlib import Path
import sys
from zipfile import ZipFile

from allocations import analyze, HERE, PREVIOUS, TAGS
from matrix import SIZES
from sources import plan_names, source_manifest


ROOT = HERE.parents[2]
BEFORE = PREVIOUS.parent / "ci-windows/gate"
EXTRA = ("runtime/heap/tuple-reject-before-promoting-or-extending",
         "runtime/heap/tuple-test-heap-mature-survivors-and-peak")
ASYNC = "tools/Validation/Erlang.AsyncMicrostateValidation/source-plan.json"
DRIVER = "component-pending-rpc-gate-child-death"


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def text_digest(path):
    return sha256(path.read_bytes().replace(b"\r\n", b"\n")).hexdigest()


def read(name):
    return json.loads((HERE / name).read_bytes())


def passed(path, count):
    suite = read(path)
    assert suite["Passed"] == count == len(suite["Tests"]) and not suite["Failed"]
    assert all(t["Status"] == "Passed" for t in suite["Tests"])
    names = [t["Name"] for t in suite["Tests"]]
    assert len(set(names)) == count
    return names


def attempts(summary):
    records = read("initial.json")
    before = records["coverage"]
    name = "oracle/compiled-module/debug-dirty424-all948-full-typed-raw"
    assert before["Total"] == 11143 and before["Failed"] == [name]
    assert before["Assemblies"] == summary["Assemblies"] and before["Catalog"] == summary["Catalog"]
    for lane, row in before["Lanes"].items():
        passing = summary["Lanes"][lane]
        assert row["Blocks"] == passing["Blocks"]
        assert row["Failed"] == int(lane == "platform")
        assert row["Passed"] + row["Failed"] == passing["Passed"]
    bad, good = records["failed"], records["isolatedTest"]
    assert bad["Name"] == good["Name"] == name
    assert bad["Status"] == "Failed" and bad["Error"][0].startswith("System.TimeoutException")
    assert good["Status"] == "Passed" and good["Milliseconds"] == 119363 < 120000 <= bad["Milliseconds"]
    for key in ("first", "isolated"):
        capture = records[key]["comparison"]
        assert capture["Equal"] == capture["Expected"] == capture["Examined"] == 948
        assert not capture["Differences"] and capture["OwnStateRows"] == 12
        assert capture["WholeTerms"] == capture["WholeRawEtf"] == {"values.etf": True, "stacks.etf": True}
        assert capture["OwnStateProtocol"] is (key == "isolated")
        if key == "first":
            error, missing = capture["Errors"]
            assert "KeyNotFoundException" in missing["OwnStateProtocol"][0]
            assert "own-state.etf" in missing["OwnStateProtocol"][0]
            assert error["Route"] == "own-state.etf" and error["Failure"][0].startswith("System.TimeoutException")
        else:
            assert not capture["Errors"]


def tests():
    old = passed(PREVIOUS / "full.json", 11141)
    current = passed("full.json", 11143)
    assert [n for n in current if n not in EXTRA] == old and all(k in current for k in EXTRA)
    focus = passed("focused.json", 172)
    assert [n for n in focus if n not in EXTRA] == passed(PREVIOUS / "focused.json", 170)
    assert set(EXTRA) <= set(focus) <= set(current)
    summary = read("coverage.json")
    assert summary["Host"] == "10.0.11" and len(summary["Assemblies"]) == 29
    assert summary["Total"] == len(current) and not summary["Failed"]
    assert digest(HERE / "full.json") == summary["Report"]
    data = (HERE / "full.json").read_bytes()
    assert b"\r" not in data and sha256(data.replace(b"\n", b"\r\n")).hexdigest() == summary["RawReport"]
    assert {k: v["Passed"] for k, v in summary["Lanes"].items()} == dict(platform=8119, terms=1726, tooling=1298)
    assert all(v["Failed"] == 0 for v in summary["Lanes"].values())
    attempts(summary)
    return set(current), summary["Assemblies"]


def observations(run):
    assert run["reference"] == "OTP-29.2.1" and run["erts"] == "17.1.4" and run["sdk"] == "10.0.400"
    assert run["referenceCommit"] == "6c3c93a67d57d665c2fe204fcf587cb22eaf328f"
    assert run["releases"]["integrated"]["source"] == run["admission"]["tree"]
    for tag, directory in zip(TAGS, (BEFORE, PREVIOUS, HERE)):
        report = read(directory / "inventory.json")["verifiedDependencies"]
        build = run["releases"][tag]
        assert build["runtime"] == report["Erlang.Runtime.dll"]
        assert len(build["dependencies"]) == 7 and all(report[k] == d for k, d in build["dependencies"].items())
    assert run["captureRuns"] == 3
    matrix = analyze(HERE / "observations.zip")
    assert matrix == read("matrix.json") and matrix["digests"]["otp.etf"] == run["fixtures"]["tuple_promotion.etf"]
    assert run["fixtures"]["tuple_alias.erl"] == read(PREVIOUS / "dispatch/images.json")["exportedSource"]
    assert all(digest(HERE / k) == d for k, d in run["observerInputs"].items())
    assert set(run["replay"]) == set(SIZES) and run["unique"] == 16978
    with ZipFile(PREVIOUS / "observations.zip") as original:
        for name, size in SIZES.items():
            row = run["replay"][name]
            assert row["rows"] == size
            assert row["sha256"] == sha256(original.read(f"otp/{name}.etf")).hexdigest()
    for name, count in (("storage", 34), ("trim", 44), ("identity", 21)):
        report = HERE / (name + ".txt")
        assert run["controls"][name] == dict(rows=count, sha256=text_digest(report))
        evidence = report.read_text(encoding="utf8").splitlines()
        if name == "identity":
            assert len(evidence) == count and all(" OK " in line for line in evidence)
        else:
            assert evidence[-1] == f"SUMMARY {count}/{count} cleared every span" and not any("FAILED" in s for s in evidence)


def driver():
    data = read("catalog.json")
    remote = data["hosted"]
    assert remote["head"] == read("run.json")["releases"]["original"]["commit"]
    assert len({v["name"] for v in data["roster"]}) == len(data["roster"]) == 23
    assert [r["name"] for r in data["roster"] if not r["hosted"]] == [DRIVER] == [remote["case"]]
    with ZipFile(HERE / "failure.zip") as archive:
        assert archive.namelist() == ["primary.txt"]
        text = archive.read("primary.txt")
        assert sha256(text).hexdigest() == remote["primarySha256"]
        assert text.count(b"NativeDriverPortRegistry.Shutdown.cs:line 73") == remote["shutdownWaits"] == 3
    local = data["local"]
    for record in [remote, *local.values()]:
        end = record["outcome"]
        assert not (end["TimedOut"] or end["ForcedCleanup"] or end["ActiveProcessesAfter"])
        assert end["ResourcesClosed"] and (end["ExitCode"] != 0) == (record is remote)
    assert set(local) == {"original", "revisedCheck", "integrated"}
    assert local["original"]["childImage"] == local["revisedCheck"]["childImage"]
    for key, row in local.items():
        assert row["checked"] == 23 and row["stages"] == 9
        assert row["joinedCloseRows"] == 0
        c = row["child"]
        assert c["Passed"] and c["ChildPhysicalExit"] and c["ChildPhysicalCleanup"]
        assert c["ActualKillIssued"] and c["ReachedActualResponse"] and c["OriginalTaskJoinedBeforeManualRelease"]
        assert c["ActualPendingCompletionContinuations"] == 1
        if key == "original":
            assert row["inputs"] == 100 and "PortReclamationVerified" not in c
            assert row["plan"] == read(PREVIOUS / "bindings.json")["plans"][ASYNC]["fileSha256"]
        else:
            assert c["PortReclamationVerified"] and row["inputs"] == 102
            assert row["plan"] == read("bindings.json")["plans"][ASYNC]["fileSha256"]
            assert set(row["faultDigests"]) == {"OriginalPendingFault", "OriginalPublicFault", "PortReclamationFault"}
    assert len(set(data["rejected"])) == len(data["rejected"]) == 12
    result = data["catalog"]
    assert result["Passed"] and result["Prepared"] == result["Expected"] == 1321
    assert result["PortableNativeOutcomes"] == 9 and result["CleanupPassed"]
    assert result["OwnStateMapProtocolEqual"] and result["CapturesWholeRawEqual"]
    assert not result["RawKeyTupleEqual"] and not result["WholeModuleCompatibilityClaimed"]


def inventory(assemblies):
    report = read("inventory.json")
    prior = read(PREVIOUS / "inventory.json")
    assert all(report[k] == prior[k] for k in ("capture", "strictStartup", "totals"))
    assert all(assemblies[name] == checksum for name, checksum in report["verifiedDependencies"].items())
    assert len(report["verifiedDependencies"]) == 10
    assert all(assemblies[row["name"] + ".dll"] == row["sha256"].lower() for row in report["assemblies"])
    assert len(report["strictStartup"]["modules"]) == 184
    totals = report["totals"]
    assert totals["registeredModules"] == 190 and totals["beamOnly"] == 1131
    assert totals["directUnionMfa"] == 3120 and totals["knownDivergence"] == 24


def sources(cases, run):
    plans = plan_names(PREVIOUS)
    plans.remove("docs/validation/part-2748/tuple-heap/monitor-current-source.json")
    plans.add("docs/validation/part-2749/monitor-current-source.json")
    bindings = source_manifest(ROOT, plans)
    assert bindings == read("bindings.json") and bindings["occurrences"] == 31170 and bindings["distinct"] == 6960
    pointer = json.loads((ROOT / ".github/validation/descriptor-poll-admission.json").read_bytes())
    assert pointer["ProductionSourceTree"] == run["admission"]["tree"]
    vm = "tools/Validation/Erlang.DescriptorPollVmValidation/source-plan.json"
    assert pointer["RawSourcePlanSha256"].lower() == run["admission"]["vmPlan"] == bindings["plans"][vm]["fileSha256"]
    assert bindings["plans"][ASYNC]["fileSha256"] in (ROOT / "tools/validate-async-microstates.ps1").read_text().lower()
    assert len(run["fixtures"]) == 12
    for name, value in run["fixtures"].items():
        assert digest(ROOT / "tests/Erlang.Tests/Resources/Beam" / name) == value
    reports = ROOT / "docs/remaining-work"
    assert text_digest(reports / "otp-runtime-inventory.json") == read("inventory.json")["inventory"]
    registry = json.loads((reports / "divergences.json").read_bytes())
    all_cases = registry["inherited"] + registry["additional"] + registry["observations"]
    assert len({(r["module"], r["function"], r["arity"]) for r in all_cases}) == len(all_cases) == 79
    assert len(registry["inherited"]) == 24 and all(r["fixStatus"] == "Open" for r in registry["inherited"])
    assert sum(r["fixStatus"] == "Open" for r in registry["additional"]) == 10
    assert sum(r["fixStatus"].startswith("Fixed ") for r in registry["additional"]) == 31
    assert len(registry["observations"]) == 14
    assert all((ROOT / "docs" / row["probe"]).is_file() and row["regression"] in cases for row in all_cases)
    updates = [r["promotionFollowUp"] for r in registry["inherited"] if "promotionFollowUp" in r]
    assert {u["regression"] for u in updates} == set(EXTRA)
    assert all((ROOT / "docs" / u["probe"]).is_file() for u in updates)


if __name__ == "__main__":
    if not __debug__ or sys.argv[1:] not in ([], ["--source"]):
        raise SystemExit("Use --source at this checkpoint and omit -O")
    names, dlls = tests()
    receipt = read("run.json")
    observations(receipt)
    driver()
    inventory(dlls)
    if sys.argv[1:]:
        sources(names, receipt)
    print("Verified 420 mature-heap workers, 21 allocator probes, 23 driver controls and 11,143 tests.")
