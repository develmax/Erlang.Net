"""Check archived Windows and Release results. Use --source on the PR correction tree."""
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path
import sys


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
GATE = HERE / "gate"
EXTRA = {
    "otp/ram-file-linked-sparse", "otp/ram-file-managed-sparse",
    "runtime/allocator-control/nonmoving-sweep-reclassifies-heap-before-repromotion",
    "runtime/resource514/inline-bit-tree-shared-leases-and-collection",
}


def read(name):
    return json.loads((HERE / name).read_bytes())


def digest(file):
    return sha256(file.read_bytes()).hexdigest()


def passing(name, count):
    report = read(name)
    assert report["Failed"] == 0 and report["Passed"] == len(report["Tests"]) == count
    assert all(t["Status"] == "Passed" for t in report["Tests"])
    names = [t["Name"] for t in report["Tests"]]
    assert len(set(names)) == len(names)
    return names


def catalog():
    prior = passing("../full.json", 11131)
    current = passing("gate/full.json", 11135)
    assert set(current).difference(prior) == EXTRA and [n for n in current if n not in EXTRA] == prior
    assert set(passing("gate/focused.json", 50)).issuperset(EXTRA)
    receipt = read("gate/coverage.json")
    first = read("gate/history.json")
    assert receipt["Total"] == 11135 and not receipt["Failed"]
    assert receipt["Report"] == digest(GATE / "full.json")
    assert receipt["Initial"] == digest(GATE / "history.json")
    assert receipt["Host"] == first["Host"] == "10.0.11"
    assert receipt["Assemblies"] == first["Assemblies"] and receipt["Catalog"] == first["Catalog"]
    assert len(first["Failed"]) == len(first["Failures"]) == 6
    assert set(first["Failed"]) == {x["Name"] for x in first["Failures"]}
    assert set(first["Failed"]) == set(passing("gate/regex.json", 1) + passing("gate/port.json", 5))
    assert first["Lanes"]["platform"]["Failed"] == 6 and first["Lanes"]["platform"]["Passed"] == 8113
    assert set(receipt["Lanes"]) == {"platform", "terms", "tooling"}
    for lane, total in (("platform", 8119), ("terms", 1718), ("tooling", 1298)):
        row = receipt["Lanes"][lane]
        assert row["Passed"] == total and row["Failed"] == 0
        assert row["Blocks"] == first["Lanes"][lane]["Blocks"]
        assert (row["Report"] == first["Lanes"][lane]["Report"]) == (lane != "platform")
    assert sum(row["Passed"] for row in receipt["Lanes"].values()) == len(current)
    return set(current), receipt["Assemblies"]


def memory(assemblies):
    rows = read("repromotion/comparison.json")
    for name, failed, total in (("probe", 4, 8), ("actual", 8, 16), ("fault", 4, 4)):
        data = rows[name]
        path = HERE / "repromotion" / name
        assert digest(path / "Program.cs") == data["source"].lower()
        assert digest(path / "Probe.csproj") == data["project"].lower()
        left, right = data["baseline"], data["candidate"]
        assert left["controller"] == right["controller"]
        assert left["total"] == right["total"] == right["passed"] == total
        assert left["failed"] == failed and left["passed"] == total - failed and right["failed"] == 0
        assert left["assemblies"].keys() == right["assemblies"].keys()
        assert {k for k, v in right["assemblies"].items() if left["assemblies"][k] != v} == {"Erlang.Runtime.dll"}
        assert right["assemblies"]["Erlang.Runtime.dll"].lower() == assemblies["Erlang.Runtime.dll"]
        published, release = data["published"], data["release"]
        assert published["total"] == release["total"] == total
        assert published["controller"] == release["controller"] == left["controller"]
        assert published["failed"] == failed and release["passed"] == total and release["failed"] == 0
        assert all(read("../coverage.json")["Assemblies"][k] == v.lower() for k, v in published["assemblies"].items())
        assert all(assemblies[k] == v.lower() for k, v in release["assemblies"].items())
        changed = {k for k, v in published["assemblies"].items() if left["assemblies"][k] != v}
        assert changed == {"Erlang.Terms.dll"}
    for path in ("repromotion/guard.json", "tails/final.json", "leases/final.json"):
        assert all(assemblies[k] == v for k, v in read(path)["assemblies"].items())
    guards = read("repromotion/guard.json")["observations"]
    assert sum(r.get("denied", 0) for r in guards) == 24
    assert sum(r.get("where") == "after" for r in guards) == 8
    tails = read("tails/final.json")["observations"]
    assert [r["depth"] for r in tails] == [1, 32, 257]
    assert all(r["rejected"] and r["stale"] and r["retired"] and r["liveDelta"] == 0 for r in tails)
    previous = read("leases/published.json")["observations"]
    latest = read("leases/final.json")["observations"]
    assert len(previous) == len(latest) == 8
    for old, new in zip(previous, latest):
        assert all(old[k] == new[k] for k in ("n", "external", "rounds", "operations", "handles"))
        assert new["handles"] == (3 if new["external"] else 1)
    assert (previous[-1]["visits"], latest[-1]["visits"]) == (32928, 160)
    assert (previous[-1]["bytes"], latest[-1]["bytes"]) == (6829568, 64512)


def checks(tests, assemblies):
    record = read("platform.json")
    assert record["cursorDriver"] == digest(HERE / "cursor.escript")
    assert record["ramFile"]["driver"] == digest(HERE / "bounds.escript")
    debug = record["debug"]
    assert debug["exit"] == 0 and debug["portableDelete"]
    for name, count in (("managed", "123"), ("original", "124")):
        run = debug["checks"][name]
        assert run["summary"]["Cases"] == count and run["summary"]["Passed"]
        assert run["receipt"]["Passed"] and run["receipt"]["CompleteErrorStacksEqual"]
    assert {x["Type"] for x in debug["transfer"] if x["Passed"]} == {"set", "bag", "duplicate_bag"}
    inventory = read("gate/inventory.json")
    assert all(assemblies[k] == v for k, v in inventory["verifiedDependencies"].items())
    assert inventory["totals"] == read("../inventory.json")["totals"]
    direct = read("gate/direct.json")
    assert direct["sourceTree"] == record["releaseSourceTree"] == read("gate/census.json")["ProductionSourceTree"]
    host = direct["testSelection"]
    assert host["passed"] == len(set(host["names"])) == 128 and set(host["names"]).issubset(tests)
    assert direct["files"] == 117 and direct["unchangedBodies"] == 111
    assert direct["modules"] == 113 and direct["exports"] == 447
    assert direct["inputs"] == read("../direct-otp/integrated.json")["inputs"]
    for mode, failures in (("Managed", 50), ("Beam", 45), ("Isolated", 50)):
        assert direct["generatedGroupsOnly"][mode] == dict(calls=32792, passed=32792, exceptions=8441, stacks=8441)
        graph = direct["ambient"][mode]
        assert graph["total"] == 3297 and graph["failures"] == sum(graph["functions"].values()) == failures
        assert len(graph["functions"]) == 14


def records(value):
    if isinstance(value, dict):
        if "Path" in value and "Sha256" in value:
            yield value
        for nested in value.values():
            yield from records(nested)
    elif isinstance(value, list):
        for nested in value:
            yield from records(nested)


def sources():
    receipt = read("gate/bindings.json")
    cached = {}
    distinct = set()
    modes = Counter()
    for name, evidence in receipt["plans"].items():
        plan = ROOT / name
        assert digest(plan) == evidence["fileSha256"], name
        measured = Counter()
        for row in records(json.loads(plan.read_bytes())):
            base = plan.parent if row.get("Scope") == "Tool" else ROOT
            if name == "docs/mfa-compatibility.json" and row["Path"].startswith("validation/"):
                base = ROOT / "docs"
            file = base / row["Path"]
            assert file.resolve().is_relative_to(ROOT) and not file.is_symlink(), file
            mode = row.get("HashMode") or "Raw"
            assert mode in ("Raw", "BinaryExact", "TextLF")
            if (file, mode) not in cached:
                data = file.read_bytes()
                if mode == "TextLF":
                    data = data.replace(b"\r\n", b"\n")
                cached[(file, mode)] = sha256(data).hexdigest(), len(data)
            identity, count = cached[(file, mode)]
            assert identity == row["Sha256"].lower(), file
            assert row.get("Bytes", count) == row.get("SealedBytes", count) == count, file
            measured[mode] += 1
            distinct.add(file)
        assert measured == evidence["methods"] and sum(measured.values()) == evidence["count"]
        modes.update(measured)
    assert modes == receipt["methods"] and sum(modes.values()) == receipt["occurrences"] == 31158
    assert len(distinct) == receipt["distinct"] == 6959 and not receipt["sealedSizes"]
    assert digest(ROOT / "docs/remaining-work/otp-runtime-inventory.json") == read("gate/inventory.json")["inventory"]
    assert digest(HERE.parent / "direct-otp/run.ps1") == read("gate/direct.json")["driver"]
    assert digest(HERE.parent / "direct-otp/Verify-Previous.ps1") == read("gate/direct.json")["previousDriver"]
    print("Verified all 31158 source records and their byte counts across 6959 files.")



def registry(tests):
    live = json.loads((ROOT / "docs/remaining-work/divergences.json").read_bytes())
    signatures = live["inherited"] + live["additional"] + live["observations"]
    keyed = {f"{t['module']}:{t['function']}/{t['arity']}": t for t in signatures}
    assert len(keyed) == len(signatures) == 77
    assert len(live["inherited"]) == 24 and all(t["fixStatus"] == "Open" for t in live["inherited"])
    assert len(live["additional"]) == 39
    assert sum(t["fixStatus"].startswith("Fixed ") for t in live["additional"]) == 29
    assert sum(t["fixStatus"] == "Open" for t in live["additional"]) == 10
    assert all(t["regression"] in tests and (ROOT / "docs" / t["probe"]).is_file() for t in signatures)
    for arity in (0, 3):
        entry = keyed[f"erlang:hibernate/{arity}"]
        assert entry["fixStatus"] == "Open" and entry["slabFollowUp"]["regression"] in tests
    large = read("large.json")
    assert large["open"] == ["ram_file:get_file/1", "ram_file:pread/3", "ram_file:read/2"]
    for name in large["open"]:
        assert keyed[name]["fixStatus"] == "Open" and keyed[name]["linkedRegression"] in tests
    assert large["managedAndLinked"]["testSource"] == digest(
        ROOT / "tests/Erlang.Tests/Otp/Kernel/Ram/RamFileContract.Protocol.cs")
    print("Verified 24 inherited open, 29 bounded fixes, 10 additional open and 14 separate observations.")


def prior_registry():
    import subprocess
    import tempfile

    parent = "bb733c63bc11169ee519e3896cd4de8f8d10c068"
    data = subprocess.check_output(["git", "cat-file", "blob", parent + ":docs/remaining-work/divergences.json"],
                                   cwd=ROOT)
    assert sha256(data).hexdigest() == "846cafe2170f5ee9d289b26e95509875c2fc563d5a455477949396944907d09b"
    with tempfile.TemporaryDirectory() as base:
        copy = Path(base) / "divergences.json"
        copy.write_bytes(data)
        subprocess.run([sys.executable, "-B", HERE.parent / "check-registry.py", copy, HERE.parent / "full.json"],
                       check=True)


def large_reply(identities):
    large = read("large.json")
    assert large["driver"] == digest(HERE / "large.escript") and large["oracleSha256"] == digest(HERE / "large.etf")
    assert large["clippedDriver"] == digest(HERE / "bounds.escript")
    assert large["clippedOracle"] == digest(HERE / "bounds.etf") == read("platform.json")["ramFile"]["otpClippedEtf"]
    assert large["oracle"] == ["{get_file,268435456,1,2,3,0}", "{pread,268435456,1,2,3,0}",
                               "{read,268435456,1,2,3,268435456}"]
    recorded = large["managedAndLinked"]
    assert recorded["runtime"] == identities["Erlang.Runtime.dll"]
    assert recorded["assemblies"] == identities["Erlang.Tests.dll"]
    assert recorded["position"] == 0 and recorded["directResult"] == "{error,enomem}"
    assert {t["Name"] for t in recorded["observations"] if t["Status"] == "Passed"} == {
        "otp/ram-file-linked-sparse", "otp/ram-file-managed-sparse"}


if __name__ == "__main__":
    if not __debug__ or sys.argv[1:] not in ([], ["--source"], ["--parent"]):
        raise SystemExit("Run without -O. Use --source on the correction tree and --parent with the previous commit available.")
    tests, identities = catalog()
    memory(identities)
    checks(tests, identities)
    large_reply(identities)
    print("Verified 11135 unique results, platform checks, heap controls and direct module observations.")
    if "--source" in sys.argv:
        sources()
        registry(tests)
    if "--parent" in sys.argv:
        prior_registry()
