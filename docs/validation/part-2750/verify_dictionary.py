from hashlib import sha256
import json
from pathlib import Path
from zipfile import ZipFile


def verify_dictionary(folder, assemblies, installed):
    def read(name):
        return json.loads((folder / name).read_bytes())

    original = read("history.json")
    runs = original["stages"]
    errors = {"get/0": 204, "get_keys/0": 204, "get_keys/1": 195, "erase/0": 7}
    native = read("native1/native.json")
    assert native["cases"] == read("native2/native.json")["cases"]
    assert native["captureSha256"].lower() == sha256((folder / "source/capture.escript").read_bytes()).hexdigest()
    counts = {"host": [1635, 314, 0], "observer": [1635, 314, 314],
              "collisions": [4753, 1188, 0], "identifiers": [1729, 432, 0]}
    assert set(native["cases"]) == set(counts)
    archive = {}
    with ZipFile(folder / "streams.zip") as z:
        assert len(z.namelist()) == len(set(z.namelist())) == 40
        for name in z.namelist():
            archive[name] = z.read(name)
    assert len(archive) == 40
    keys = set()
    for case, items in native["cases"].items():
        for name, expected in items.items():
            key = "otp/" + case + "/" + name
            assert sha256(archive[key]).hexdigest() == expected.lower()
            keys.add(key)
    classic = read("classic/dictionary.json")
    for lane in ("mixed", "stripped"):
        assert runs["before"][lane]["mismatches"] == errors
        assert not runs["host"][lane]["mismatches"] and not runs["after"][lane]["mismatches"]
        for case, prior in (("collisions", [300, 120, 0]), ("identifiers", [170, 68, 0])):
            assert [s["mismatches"] for s in runs["host"][lane]["cases"][case]["summaries"]] == prior
        details = read(lane + "/report.json")
        chosen = assemblies if lane == "mixed" else installed
        assert len(details["assemblies"]) == 6
        assert all(chosen[k] == v.lower() for k, v in details["assemblies"].items())
        assert details["nativeSha256"].lower() == sha256((folder / ("native1" if lane == "mixed" else "native2") / "native.json").read_bytes()).hexdigest()
        assert len(details["checks"]) == len(counts)
        for case, expected in counts.items():
            row = details["checks"][lane + "/" + case]
            assert row["exit"] == 0 and row["pass"] and not row["beam"] and not row["groups"]
            assert row["runtimeSha256"].lower() == chosen["Erlang.Runtime.dll"]
            if lane == "stripped":
                assert row["strict"] and row["pinned"] == 0
            assert [s["count"] for s in row["summaries"]] == expected
            for result in row["summaries"]:
                stem = result["name"]
                key = lane + "/" + case + "/" + stem + ".actual.etf"
                keys.add(key)
                source = "otp/" + case + "/" + stem + ".etf"
                assert archive[key] == archive[source]
                assert result["identical"] and not result["mismatches"]
                assert result["expectedSha256"] == result["actualSha256"]
                assert result["actualSha256"].lower() == sha256(archive[key]).hexdigest()
        values = classic["profiles"]["strict" if lane == "stripped" else "mixed"]
        assert values["calls"] == 1635 and values["processInfoMatches"] == 314
        assert not values["mismatches"] and values["expected"] == values["actual"]
    assert set(archive) == keys
    matrix = original["postCapture"]
    seen = 0
    for profile in ("source", "metadata", "dynamic"):
        before, after = [matrix[state][profile] for state in ("before", "after")]
        assert len(before) == len(after) == 6
        for lane, row in before.items():
            comparison = after[lane]
            assert not row["observerPassed"] and comparison["observerPassed"]
            assert all(row[k] == comparison[k] for k in ("rows", "exact", "actualEtf", "oracleEtf"))
            seen += 1
    assert seen == 18
