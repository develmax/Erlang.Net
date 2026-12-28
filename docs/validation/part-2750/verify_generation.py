from collections import Counter
from hashlib import sha256
import json
from zipfile import ZipFile


LANES = ("Managed", "Beam", "Isolated")
PROFILES = ("standalone", "assembler", "callTypes", "compiler", "control", "data",
            "library", "linked", "manager", "server", "service", "sharing", "ssa",
            "traversal", "types", "utilities", "xmlExport")


def check_generation(folder, tests, inventory=None):
    with ZipFile(folder / "generation.zip") as stream:
        assert len(stream.namelist()) == len(set(stream.namelist())) == 119
        docs = {name: stream.read(name) for name in stream.namelist()}
    results = json.loads(docs["main/results.json"])
    assert results["otp"] == "29.2.1" and results["erts"] == "17.1.4"
    assert results["sourceCommit"] == "6c3c93a67d57d665c2fe204fcf587cb22eaf328f"
    assert results["sdk"] == "10.0.400"
    assert len(results["focusedTestsPassed"]) == len(set(results["focusedTestsPassed"])) == 243
    assert set(results["focusedTestsPassed"]) <= tests
    assert results["utilities"]["negativeGeneratorCases"] == 175
    assert results["fullSuiteAdmission"]["status"] == "prepared"
    calls = Counter()
    frames = Counter()
    signatures = set()
    for profile in PROFILES:
        group = results if profile == "standalone" else results[profile]
        assert group["moduleCount"] == len(group["modules"])
        entries = {(m["module"], e["mfa"]) for m in group["modules"] for e in m["entries"]}
        assert group["mfaCount"] == len(entries)
        signatures.update(entries)
        primary = {r["mode"]: r for r in group["modes"] if r["mode"] in LANES}
        assert set(primary) == set(LANES)
        for lane, row in primary.items():
            assert row["ManagedOnly"] == (lane != "Beam")
            assert row["passed"] == row["results"] == row["total"] > 0
            assert row["exceptions"] == row["traces"]
            calls[lane] += row["total"]
            frames[lane] += row["traces"]
    assert len(signatures) == 704 and len({m for m, _ in signatures}) == 132
    fread = json.loads(docs["main/fread.json"])
    assert fread["entries"] == [{"arity": 2, "calls": 1219}, {"arity": 3, "calls": 1161}]
    signatures.update(("io_lib_fread", "fread/" + str(e["arity"])) for e in fread["entries"])
    counts = Counter(m for m, _ in signatures)
    assert len(counts) == 133 and len(signatures) == 706
    if inventory is not None:
        assert inventory["generatedManifestSha256"] == results["manifestSha256"]
        assert counts == {m["name"]: m["directRegistrations"] for m in inventory["modules"] if m["generatedSource"]}
    for lane in LANES:
        assert calls[lane] == 63906 and frames[lane] == 13336
        detail = json.loads(docs["main/fread-" + lane + ".json"])
        assert detail["digest"] == fread["digest"] and detail["backend"] == lane
        assert detail["ManagedOnly"] == (lane != "Beam")
        assert detail["observations"] == detail["results"] == detail["equal"] == 2380
        assert detail["traces"] == 54 and detail["mismatches"] == []
        annotations = next(r for r in results["annotations"]["modes"] if r["mode"] == lane)
        assert annotations["total"] == annotations["passed"] == annotations["results"] == 4242
        assert annotations["traces"] == annotations["exceptions"] == 1870
    for section in ("Compiler", "Types"):
        rows = results[section.lower()]["atomOrderChecks"]
        assert len(rows) == 3
        for row in rows:
            lane = row["mode"]
            main = docs[f"main/{section}-{lane}.json"]
            raw = docs[f"main/{section}-Ambient-{lane}.json"]
            assert sha256(main).hexdigest().upper() == row["exactReportSha256"]
            assert sha256(raw).hexdigest().upper() == row["ambient"]["reportSha256"]
            failures = json.loads(raw)["failures"]
            if section == "Compiler":
                assert len(failures) == (45 if lane == "Beam" else 50)
                assert len({v["Function"] for v in failures if v["Module"] == "graph"}) == 14
            else:
                assert len(failures) == (0 if lane == "Beam" else 1)
                assert all(v["Function"] == "limit_depth" for v in failures)
    cases = json.loads(docs["wire/map-transport-results.json"])["observations"]
    assert len(cases) == len({(r["profile"], r["mode"], r["encoding"]) for r in cases}) == 18
    for row in cases:
        profile, lane, transport = row["profile"], row["mode"], row["encoding"]
        assert profile in ("compiler", "types") and lane in LANES
        if transport == "changed":
            assert row["exit"] == 2 and row["reason"] == "Transported ETF terms differ from the original capture"
            continue
        assert transport in ("wire", "canonical")
        assert row["total"] == (3297 if profile == "compiler" else 3924)
        assert row["results"] == row["passed"] and row["exceptions"] == row["traces"]
        different = profile == "compiler" and transport == "canonical"
        assert row["total"] - row["passed"] == (45 if different else 0)
        assert row["exit"] == int(different)
        raw = docs[f"wire/{profile}-{lane}-{transport}.json"]
        assert row["rawSha256"].lower() == sha256(raw).hexdigest()
    language = json.loads(docs["language/results.json"])
    assert len(language) == len({(r["profile"], r["mode"]) for r in language}) == 6
    for row in language:
        config, lane = row["profile"], row["mode"]
        assert config in ("release", "test_features") and lane in LANES
        target = 2298 if config == "release" else 2450
        stacks = 601 if config == "release" else 637
        data = json.loads(docs[f"language/{config}/language-{lane}.json"])
        assert data["Digest"] == row["digest"] and data["backend"] == lane
        assert data["observations"] == data["results"] == data["equal"] == row["equal"] == target
        assert data["traces"] == data["exceptions"] == row["traces"] == stacks
        assert data["ManagedOnly"] == (lane != "Beam") and not data["mismatches"]
        if lane != "Beam":
            assert row["rejections"] == data["rejections"] == 30
