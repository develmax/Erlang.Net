"""Verify the Part 2750 receipts offline. Add --source at this revision."""
from hashlib import sha256
import json
from pathlib import Path
import sys
from zipfile import ZipFile

from verify_dictionary import verify_dictionary
from verify_generation import check_generation

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
PREVIOUS = HERE.parent / "part-2749"
FAILURE = "compiler/beam/rematerializes-private-singletons-after-call-effects"


def read(name):
    return json.loads((HERE / name).read_bytes())


def digest(data):
    return sha256(data).hexdigest()


def archive(name):
    with ZipFile(HERE / name) as z:
        assert len(set(z.namelist())) == len(z.namelist())
        return {k: z.read(k) for k in z.namelist()}


def same_libraries(inputs, assemblies, count):
    assert len(inputs) == count
    assert all(assemblies[name] == value for name, value in inputs.items())


def reductions(assemblies):
    raw = archive("reductions.zip")
    assert len(raw) == 251
    attempts = json.loads(raw["ets1234.json"])
    for i, successes in enumerate((61, 3, 6, 62), 1):
        name = f"ets{i}"
        stage = attempts["attempts"][name]
        assert stage["successful"] == successes
        assert digest(raw[name + "/runs.json"]) == stage["receipt"]
    for tag, expected, cases in (("ets4", 15366, 62), ("arith1", 7749, 18)):
        record = json.loads(raw[tag + "/runs.json"])
        same_libraries(record["runner"]["assemblies"], assemblies, 7)
        assert record["otp"] == "29.2.1" and not record["failures"]
        assert record["matchingCharges"] == record["matchingValues"] == record["rows"] == expected
        count = rows = 0
        for group, data in record["groups"].items():
            for case, result in data["cases"].items():
                assert result["exact"] and set(result["streams"]) == {"net", "otp1", "otp2"}
                assert len(set(result["streams"].values())) == 1
                for channel, value in result["streams"].items():
                    assert digest(raw[f"{tag}/{group}/{case}/{channel}.etf"]) == value
                for check in (result, result["schedulerComparison"]):
                    assert check["matchingCharges"] == check["matchingValues"] == result["rows"]
                    assert not check["differentCharges"] and not check["differentValues"]
                count += 1
                rows += result["rows"]
        assert count == cases and rows == expected
    baseline = json.loads(raw["seq1-baseline.json"])
    assert len(baseline["comparisons"]) == 20 and not baseline["nativeDigestChanges"]
    assert baseline["summary"] == read("sequence.json")["summary"]


def sequence(assemblies):
    expected = read("sequence.json")
    sites = read("site-evidence.json")
    for label, filename in (("seq1", "sequence.zip"), ("seqdiag1", "diagnostics.zip")):
        raw = archive(filename)
        summary = json.loads(raw["summary.json"])
        assert digest(raw["summary.json"]) == sites[label]["source"]
        assert summary["assemblies"] == sites[label]["assemblies"] == expected["libraries"]
        same_libraries(summary["assemblies"], assemblies, 20)
        regular = label == "seq1"
        if regular:
            assert sites[label]["source"] == expected["summary"]
            assert summary["profiles"].keys() == expected["profiles"].keys()
            assert len(summary["profiles"]) == 14
        else:
            assert set(summary["profiles"]) == {"cold", "unreserved"}
            types = expected["profiles"]["types"]
            assert digest(raw["types/evidence.json"]) == types["proof"]
            before = raw["types/list-types.tsv"].splitlines()
            after = raw["types/projection.tsv"].splitlines()
            assert len(before) == len(after) == types["rows"] == 8670
            for original, result in zip(before, after):
                decision, rest = result.split(b"\t", 1)
                assert original == rest and decision == original.split(b"\t")[2]
            assert sum(line.startswith(b"no\t") for line in after) == types["noReturn"] == 6083
        for name, row in summary["profiles"].items():
            assert row["exitCode"] == int(not regular)
            assert row["status"] == ("equal" if regular else "different")
            prefix = "artifacts/" + row["run"] + "/"
            if name == "types":
                continue
            if name == "fconv":
                assert row["rowsPerRun"] == 565
                assert len({raw[prefix + "fixtures/" + f + ".etf"] for f in ("n1", "n2", "oracle")}) == 1
                continue
            receipt = raw[name + "-receipt.json"]
            if regular:
                assert digest(receipt) == expected["profiles"][name]["receipt"]
            report = json.loads(receipt)
            assert report["matrixDigest"] == row["matrixDigest"]
            for case, result in report["cases"].items():
                for oracle in ("otp1", "otp2"):
                    assert digest(raw[prefix + oracle + "-" + case + ".etf"]) == result["native"]
                values = set()
                for route in row["providers"]:
                    value = digest(raw[prefix + route + "-" + case + ".etf"])
                    values.add(value)
                    equal = regular or case == "sites"
                    assert result[route]["termDigest"] == value
                    assert result[route]["passed"] == (value == result["native"]) == equal
                assert len(values) == 1
    diagnostic = sites["seqdiag1"]["profiles"]
    for route in ("managed", "beam"):
        assert len(diagnostic["cold"]["cases"]["fresh"]["differences"][route]) == 4
        assert len(diagnostic["unreserved"]["cases"]["calls"]["differences"][route]) == 2


def services(assemblies, source):
    folder = HERE / "services"
    pins = read("services/Pins.json")
    assert len(pins["packets"]) == 6
    for path in (folder, folder / "receipts"):
        for line in (path / "SHA256SUMS").read_text().splitlines():
            value, filename = line.split("  ", 1)
            assert digest((path / filename).read_bytes()) == value
    for mode, count in (("linked", 7), ("stripped", 6)):
        record = read(f"services/receipts/{mode}.json")
        if mode == "linked":
            same_libraries(record["inputs"], assemblies, count)
            linked = set(record["inputs"])
        else:
            assert set(record["inputs"]) == linked - {"Erlang.Runtime.Beam.dll"}
            assert all(v != assemblies[k] for k, v in record["inputs"].items())
        assert ("Erlang.Runtime.Beam.dll" in record["inputs"]) == (mode == "linked")
        assert record["fixtures"] == pins["packets"]
        assert record["pins"] == digest((folder / "Pins.json").read_bytes().replace(b"\r\n", b"\n"))
        for route, fixtures in record["routes"].items():
            logs = (folder / "receipts" / (route + ".out")).read_text().splitlines()
            assert len(fixtures) == (3 if route == "Beam" else 5)
            for name in fixtures:
                value = pins["packets"][name + ".etf"]
                assert sum(s.startswith(f"PASS {route} {name} ") and s.endswith(value.upper()) for s in logs) == 1
        if source:
            tests = ROOT / "tests/Erlang.Tests"
            assert digest((tests / "Otp/Kernel/Safe/SafeSupervisorContract.Controller.cs").read_bytes()) == record["controller"]
            for name, value in pins["packets"].items():
                assert digest((tests / "Resources/Beam" / name).read_bytes()) == value
    verify_dictionary(HERE / "dictionary", assemblies, record["inputs"])


def sources(cases):
    sys.path.insert(0, str(HERE.parent / "part-2748/tuple-heap"))
    from sources import source_manifest

    plans = set(read(PREVIOUS / "bindings.json")["plans"])
    plans.remove("docs/validation/part-2749/monitor-current-source.json")
    plans.add("docs/validation/part-2750/monitor-current-source.json")
    data = source_manifest(ROOT, plans)
    assert data == read("bindings.json")
    assert len(plans) == 23 and data["occurrences"] == 32587 and data["distinct"] == 7222
    docs = ROOT / "docs"
    registry = read(docs / "remaining-work/divergences.json")
    rows = registry["inherited"] + registry["additional"] + registry["observations"]
    assert len({(r["module"], r["function"], r["arity"]) for r in rows}) == len(rows)
    assert all((docs / r["probe"]).is_file() and r["regression"] in cases for r in rows)
    assert len(registry["inherited"]) == 24 and all(r["fixStatus"] == "Open" for r in registry["inherited"])
    assert len(registry["observations"]) == 15
    report = docs / "remaining-work/otp-runtime-inventory.json"
    assert digest(report.read_bytes().replace(b"\r\n", b"\n")) == read("inventory.json")["inventory"]
    for k in ("assemblies", "strictStartup", "totals"):
        assert read(report)[k] == read("inventory.json")[k]
    manifest = read("source-bundle.json")
    for name, value in manifest["siblingInputs"].items():
        assert digest((ROOT / name).read_bytes()) == value
    return read(report)


def validate():
    summary = read("coverage.json")
    current = read("full.json")
    before = read("initial.json")
    assert current["Passed"] == len(current["Tests"]) == summary["Total"] == 11408
    assert not summary["Failed"] and not current["Failed"]
    assert all(t["Status"] == "Passed" for t in current["Tests"])
    names = [t["Name"] for t in current["Tests"]]
    old = [t["Name"] for t in read(PREVIOUS / "full.json")["Tests"]]
    kept = set(old)
    assert len(kept) == 11143 and [n for n in names if n in kept] == old
    assert len(set(names)) == len(names)
    assert digest((HERE / "full.json").read_bytes()) == summary["Report"]
    assert {k: v["Passed"] for k, v in summary["Lanes"].items()} == dict(platform=8293, terms=1773, tooling=1342)
    bucket = "HOST/library420/ets-index-authoritative-buckets-growth-freeze-and-key-lookup"
    assert before["coverage"]["Failed"] == [bucket, FAILURE]
    assert [t["Name"] for t in before["failed"]] == [bucket, FAILURE]
    retest = read("retest.json")
    assert retest["Passed"] == len(retest["Tests"]) == 7 and not retest["Failed"]
    assert {bucket, FAILURE} <= {t["Name"] for t in retest["Tests"] if t["Status"] == "Passed"}
    assert (HERE / "fixation.txt").read_text().strip() == "{260,260,260,260,[265,270,275,280,285,290,295,300,305,310,311]}"
    assert before["coverage"]["Catalog"] == summary["Catalog"]
    original = before["coverage"]["Assemblies"]
    assemblies = summary["Assemblies"]
    assert len(assemblies) == 29 and original.keys() == assemblies.keys()
    assert [k for k in assemblies if assemblies[k] != original[k]] == ["Erlang.Tests.dll"]
    inventory = read("inventory.json")
    same_libraries(inventory["verifiedDependencies"], assemblies, 10)
    assert inventory["capture"] == read(PREVIOUS / "inventory.json")["capture"]
    totals = inventory["totals"]
    assert totals["registeredModules"] == 223 and totals["beamOnly"] == 1098
    assert totals["directUnionMfa"] == 3680 and totals["missingDirectMfa"] == 39689
    assert totals["knownDivergence"] == 24 and totals["fullyManaged"] == 0
    bundles = read("source-bundle.json")
    arithmetic = read("arithmetic-bundle.json")
    assert arithmetic["base"] == read("sequence.json")["sourceManifest"] == digest((HERE / "source-bundle.json").read_bytes())
    for directory, files in ((HERE, bundles["files"]), (HERE / "arith-reductions", arithmetic["inputs"])):
        for name, record in files.items():
            data = (directory / name).read_bytes()
            assert len(data) == record["size"] and digest(data) == record["sha256"]
    live = bool(sys.argv[1:])
    check_generation(HERE, set(names), sources(set(names)) if live else None)
    reductions(original)
    sequence(original)
    services(original, live)
    print("Verified 11,408 Release cases, generated routes, dictionary, services and reduction receipts.")


if __name__ == "__main__":
    if not __debug__ or sys.argv[1:] not in ([], ["--source"]):
        raise SystemExit("Use --source at Part 2750 and omit -O")
    validate()
