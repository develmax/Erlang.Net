"""Verify the 512-byte readonly captures of physical.py, including live slab layouts."""
import argparse
import itertools
import json
from pathlib import Path

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("capture", type=Path, help="Full JSON report written by physical.py")
parser.add_argument("report", type=Path)
args = parser.parse_args()
capture = json.loads(args.capture.read_text(encoding="utf-8"))
frequency = capture["frequency"]
assert frequency > 0
rows = {k: v for k, v in capture["rows"].items() if k.endswith(",512}")}
errors = []
shape = []
held = []
cases = list(itertools.product((233, 317, 403), ("true", "false"), ("true", "false")))


def check(key, passed, *explanation):
    if not passed:
        errors.append([key, *explanation])


def inspect(key, phase, snapshot, length, roots, free, expected_lengths):
    state = snapshot["state"]
    old = phase != "during"
    slabs = snapshot["slabs"]
    separate = sum(s["len"] for s in slabs if s["loc"] == "True")
    ordinary = [s for s in slabs if s["loc"] == "False"]
    expected = length + (233 if old else 0)
    check(key, state["physical"] == expected + separate == sum(s["len"] for s in slabs),
          phase, "physical", state["physical"], expected + separate)
    check(key, state["aggregate"] == expected and state["young"] == (233 if old else 24),
          phase, "young or total", state["young"], state["aggregate"])
    check(key, state["borrowed"] == 0 and not any(s["frag"] != "False" for s in slabs),
          phase, "borrow or transient fragment")
    check(key, (state["old"] >= 0) == old and len(ordinary) == 1 + int(old),
          phase, "generation ownership")
    targets = [s for s in ordinary if not old or state["old"] == s["slab"]]
    if len(targets) != 1:
        check(key, False, phase, "missing target")
        return None
    slab = targets[0]
    actual = [slab[k] for k in ("len", "root", "hdr", "free")]
    check(key, actual == [length, roots, 3, free], phase, "slab", actual)
    blocks = [b for b in snapshot["blocks"] if b["block"] == slab["slab"]]
    sizes = sorted(b["len"] for b in blocks)
    check(key, sizes == expected_lengths, phase, "reservations", sizes)
    cursor = 0
    for block in sorted(blocks, key=lambda b: b["offset"]):
        check(key, cursor == block["offset"] and block["published"] == "False",
              phase, "missing, overlapping or pinned block", block)
        cursor += block["len"]
    check(key, cursor == length - free - (0 if old else 1), phase, "used words", cursor)
    if old:
        young = [s["len"] for s in ordinary if s["slab"] != state["old"]]
        check(key, young == [233], phase, "young", young)
    return {"generationIndex": slab["slab"], "length": slab["len"], "free": slab["free"],
            "roots": slab["root"], "headers": slab["hdr"], "numeric": cursor - slab["root"] - slab["hdr"],
            "sourceLocations": separate, "elapsedTicks": snapshot["stamp"]}


check("coverage", len(rows) == len(cases), "binary rows", len(rows))
for size, kill, shared in cases:
    key = f"{{proc_lib,233,{size},24,{kill},{shared},512}}"
    phases = rows.get(key, {})
    accepted = kill == "false" or size >= 303 + (64 if shared == "true" else 0)
    names = ["before", "during", *(["active", "retained"] if accepted else []), "retired"]
    check(key, list(phases) == names, "phases", list(phases))
    check(key, phases.get("retired", {}).get("state", {}).get("capacity") == 0, "not retired")
    snapshots = {}
    if "during" in phases:
        snapshots["during"] = inspect(key, "during", phases["during"], 24, 10, 4, [2, 2, 2, 2, 3, 3, 5])
    if "active" in phases and "retained" in phases:
        for name in ("active", "retained"):
            snapshots[name] = inspect(key, name, phases[name], 51, 4, 38, [2, 3, 3, 5])
        dt = (phases["retained"]["stamp"] - phases["active"]["stamp"]) * 1000 / frequency
        check(key, dt > 0, "nonpositive hold", dt)
        held.append(dt)
        snapshots["heldMs"] = dt
    shape.append({"request": key, **snapshots})
report = {"baselineErrors": capture["errors"], "binaryErrors": errors, "binaryRows": shape,
          "heldCount": len(held), "heldMinMs": min(held, default=None), "heldMaxMs": max(held, default=None)}
args.report.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
print(len(rows), len(errors), len(held), report["heldMinMs"], report["heldMaxMs"])
if capture["errors"] or errors:
    print(*errors[:3], sep="\n")
    raise SystemExit(1)

