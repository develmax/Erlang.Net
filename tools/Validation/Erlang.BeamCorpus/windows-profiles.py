"""Reproduce the Windows prebuild separately from target compiler regression."""
import hashlib
import json
import shutil
import sys
from collections import Counter
from pathlib import Path

BASE = Path(__file__).resolve().parent / "Baseline"


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def partition(work):
    plan = json.loads((BASE / "windows-profiles.json").read_bytes())
    pins = json.loads((BASE / "independent-images.json").read_bytes())
    fresh = set(plan["platform"] + plan["schemas"])
    changes = plan["targetDifferences"]
    require(len(fresh) == 5 and fresh <= pins.keys(), "Invalid platform/schema partition")
    require(len(changes) == 165 and changes.keys() <= pins.keys() - fresh, "Invalid target scope")
    require(all(value != pins[name]["otp"] for name, value in changes.items()), "Redundant pin")
    names = (work / "queue.txt").read_text().splitlines()
    require(names and len(names) == len(set(names)) and set(names) <= pins.keys(), "Invalid queue")
    return names, [name for name in names if name not in fresh], changes


def prepare(work):
    names, old, _ = partition(work)
    for profile, paths in (("target", names), ("prebuilt", old)):
        folder = work / profile
        folder.mkdir()
        (folder / "queue.txt").write_bytes("".join(name + "\n" for name in paths).encode())


def validate(folder, names, pins, changes):
    require((folder / "queue.txt").read_text().splitlines() == names, "Changed profile queue")
    if not names:
        return {}
    report = json.loads((folder / "report.json").read_bytes())
    rows = {row["Beam"].replace("\\", "/"): row for row in report["Modules"]}
    require(report["OtpVersion"] == "29.2.1" and report["Total"] == len(names)
            and len(report["Modules"]) == len(names) and rows.keys() == set(names), "Wrong report")
    root = folder / "report.json.generated"
    require({p.relative_to(root).as_posix() for p in root.rglob("*.beam")} == set(names),
            "Unexpected generated files")
    hashes = {}
    for name, row in rows.items():
        expected = "Different" if name in changes else "Equal"
        require(row["Status"] == expected, f"{folder.name}: unexpected status for {name}")
        digest = hashlib.sha256((root / name).read_bytes()).hexdigest()
        require(digest == changes.get(name, pins[name]), f"{folder.name}: changed bytes for {name}")
        hashes[name] = digest
    require(Counter(row["Status"] for row in rows.values()) == report["Counts"], "Wrong counts")
    (folder / "sha256.json").write_text(json.dumps(hashes, indent=2), encoding="utf-8")
    print(folder.name, report["Counts"])
    return rows


def assemble(work):
    names, old, changes = partition(work)
    pins = json.loads((work / "reference-sha256.json").read_bytes())
    target = validate(work / "target", names, pins, changes)
    prebuilt = validate(work / "prebuilt", old, pins, {})
    output = work / "report.json.generated"
    output.mkdir()
    rows = []
    for name in names:
        folder, row = ("prebuilt", prebuilt[name]) if name in prebuilt else ("target", target[name])
        require(row["Status"] == "Equal", "Unexpected reproduction difference: " + name)
        (output / name).parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(work / folder / output.name / name, output / name)
        rows.append(row)
    report = dict(OtpVersion="29.2.1", Total=len(rows), Counts=dict(Counter(r["Status"] for r in rows)),
                  Modules=rows)
    with (work / "report.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)


if __name__ == "__main__":
    {"prepare": prepare, "assemble": assemble}[sys.argv[1]](Path(sys.argv[2]))
