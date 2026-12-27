"""Inspect real process slabs from a --profile physical lane without changing ETF comparisons."""
import argparse
import json
from pathlib import Path
import re

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("lane", type=Path, help="One managed, beam or strict .stderr file")
parser.add_argument("report", type=Path)
args = parser.parse_args()
data = args.lane.read_bytes()
text = data.decode("utf-16" if data.startswith(b"\xff\xfe") else "utf-8", errors="replace")
frequency = int(re.search(r"frequency=(\d+)", text).group(1))
assert frequency > 0
records = {}
for line in text.splitlines():
    parts = re.search(r"(before|during|active|retained|retired) (\{[^}]+\}) (.+)", line)
    if not parts:
        continue
    phase, request, tail = parts.groups()
    request = request.replace(" ", "")
    sample = records.setdefault(request, {}).setdefault(phase, {"slabs": [], "blocks": []})
    values = {k: int(v) if v.lstrip("-").isdigit() else v for k, v in re.findall(r"(\w+)=([^ ]+)", tail)}
    if "stamp" in values:
        assert "stamp" not in sample
        sample["state"] = values
        sample["stamp"] = values["stamp"]
    elif "slab" in values:
        sample["slabs"].append(values)
    elif "block" in values:
        sample["blocks"].append(values)
    else:
        raise ValueError(line)

errors, elapsed = [], []
if len(records) != 36:
    errors.append(("coverage", len(records)))
for key, phases in records.items():
    _, minimum, size, threshold, kill, shared, payload = key[1:-1].split(",")
    if "before" not in phases or "during" not in phases or "retired" not in phases:
        errors.append((key, "incomplete", sorted(phases)))
        continue
    if phases["retired"]["state"]["capacity"] != 0:
        errors.append((key, "live after retirement"))
    active = "active" in phases
    if active != ("retained" in phases):
        errors.append((key, "missing retained sample"))
        continue
    times = [p["stamp"] for p in phases.values()]
    if times != sorted(times):
        errors.append((key, "unordered timestamps"))
    binary = payload != "0"
    major = threshold == "0"
    peak = int(minimum) + (13 if major else 20) if not binary else 303 + (64 if shared == "true" else 0)
    if active != (kill == "false" or int(size) >= peak):
        errors.append((key, "unexpected outcome", active))
    if not active:
        continue
    ticks = phases["retained"]["stamp"] - phases["active"]["stamp"]
    if ticks <= 0:
        errors.append((key, "nonpositive interval"))
    elapsed.append(1000 * ticks / frequency)
    for stage in ("active", "retained"):
        sample = phases[stage]
        state, slabs = sample["state"], sample["slabs"]
        if state["physical"] != sum(slab["len"] for slab in slabs):
            errors.append((key, stage, "wrong physical sum"))
        old = 0 if major else 51 if binary else 12
        if state["aggregate"] != int(minimum) + old or state["young"] != int(minimum):
            errors.append((key, stage, "wrong capacity", state["young"], state["aggregate"]))
        if not major:
            live = [s for s in slabs if s["slab"] == state["old"] and s["len"] == old and s["free"] < old]
            if not live or not binary and (live[0]["free"], live[0]["root"]) != (10, 2):
                errors.append((key, stage, "missing live old cells"))
result = {"frequency": frequency, "rows": records, "errors": errors,
          "activeCount": len(elapsed), "heldMinMs": min(elapsed, default=None), "heldMaxMs": max(elapsed, default=None)}
args.report.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
print(len(records), len(errors), len(elapsed), result["heldMinMs"], result["heldMaxMs"])
if errors:
    print(*errors[:3], sep="\n")
    raise SystemExit(1)
