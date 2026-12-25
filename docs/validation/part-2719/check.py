from pathlib import Path
import json
import sys

rows = json.loads(Path(sys.argv[1]).read_bytes())
baseline = Path(__file__).parent.parent / "part-2717" / "fields.json"
expected = json.loads(baseline.read_bytes())
heap = sys.argv[2] if len(sys.argv) > 2 else "233"
if len(rows) != len(expected):
    raise SystemExit("Unexpected case count")
remaining = []
for index, (row, reference) in enumerate(zip(rows, expected)):
    if not row["layout"] or not row["exitMatches"] or row["function"] != reference["function"]:
        raise SystemExit(f"Case {index} changed exit reason, function or layout")
    fields = row["fields"]
    for field, original in zip(fields, reference["fields"], strict=True):
        key = field["key"]
        value = heap if key == "heap_size" else original["original"]
        if key != original["key"] or field["original"] != value:
            raise SystemExit(f"Changed OTP reference in case {index}: {field}")
        if field["equal"]:
            continue
        if key != "reductions" or not any(
            item["key"] == "error_info" and "otp_audit_absent" in item["original"]
            for item in fields
        ):
            raise SystemExit(f"Case {index}: {field}")
        remaining.append((index, value, field["managed"]))
print("Remaining missing-module reductions (case, OTP, managed)", remaining)
