"""Split paired OTP outcomes without treating a returned error tuple as an exception."""
import csv
import json
from collections import Counter
from pathlib import Path

root = Path(__file__).resolve().parent
report = json.loads((root / "report.json").read_bytes())
counts = {"Managed": Counter(), "Beam": Counter()}
for row in report["results"]:
    for probe in row["probes"]:
        key = row["name"], f"{probe['function']}/{probe['arity']}"
        wrapper = probe["expected"].split(",", 1)[0]
        if not probe["equal"] or wrapper not in ("{ok", "{error"):
            raise ValueError((key, probe))
        counts[row["backend"]][key, wrapper] += 1
if counts["Beam"] != counts["Managed"]:
    raise ValueError("Backend outcome counts differ")
summary = Counter()
with (root / "outcomes.csv").open("w", encoding="utf8", newline="") as stream:
    writer = csv.writer(stream, lineterminator="\n")
    writer.writerow(["module", "signature", "returnedPerBackend", "raisedPerBackend", "observed"])
    for entry in report["entries"]:
        key = entry["module"], entry["signature"]
        returned, raised = (counts["Managed"][key, tag] for tag in ("{ok", "{error"))
        if returned + raised != entry["casesPerBackend"]:
            raise ValueError(key)
        label = "both" if returned and raised else "return" if returned else "error" if raised else "none"
        writer.writerow([*key, returned, raised, label])
        summary[label] += 1
print(summary)
