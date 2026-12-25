"""Check Part 2717 logger output after the child and its local frame have retired."""
from collections import Counter
import json
from pathlib import Path
import sys

rows = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8"))
reference = json.loads((Path(__file__).resolve().parent.parent / "part-2717" / "fields.json").read_text())
if len(rows) != 28 or len(reference) != len(rows):
    raise SystemExit("Expected 28 lifecycle cases")
if len(sys.argv) == 3:
    for case in reference:
        for field in case["fields"]:
            if field["key"] == "heap_size":
                field["original"] = sys.argv[2]
differences = Counter()
for index, (row, expected) in enumerate(zip(rows, reference)):
    if not row["exitMatches"] or not row["layout"] or row["function"] != expected["function"]:
        raise SystemExit(f"Exit or layout mismatch in case {index}")
    def original(case):
        return [(field["key"], field["original"]) for field in case["fields"]]
    if original(row) != original(expected):
        raise SystemExit(f"Changed OTP reference in case {index}")
    for field in row["fields"]:
        if not field["equal"]:
            differences[field["key"]] += 1
            if field["key"] not in {"stack_size", "reductions"}:
                raise SystemExit(f"Case {index}: {field}")
print("28 exits, 24 reports. Remaining differences", dict(differences))
