"""Render the observation table and reject incomplete reports."""
import json
from pathlib import Path
import re
import sys

report = json.loads(Path(sys.argv[1]).read_text())
if report["otpRelease"] != "29.1.1" or report["roslyn"]["exit"]:
    sys.exit("Wrong oracle or failed Roslyn build")
here = Path(__file__).resolve().parent
expected = {p.stem for d in [here, here.parent/"cli-files"] for p in d.glob("*.erl")}
if expected | {"signal", "brook"} != report["rows"].keys():
    sys.exit("Missing or unexpected inputs")


def validate(module, row):
    if not row["otp"]["match"]:
        sys.exit(f"Invalid oracle for {module}")
    for name in ("otp", "clr", "beam"):
        item = row[name]
        if "match" not in item or not ({"run", "excluded"} & item.keys()):
            sys.exit(f"Incomplete {name} observation for {module}")
    if row["otp"]["build"]["exit"]:
        if "match" in row["dotnetBeam"] and row["dotnetBeam"]["match"] != row["beam"]["match"]:
            sys.exit(f"Inconsistent shared rejection for {module}")
    else:
        if "match" not in row["dotnetBeam"]:
            sys.exit(f"Missing BEAM runtime observation for {module}")
        if row["beam"]["build"]["artifact"]:
            equal = row["otp"]["build"]["sha256"] == row["beam"]["build"]["sha256"]
            if equal != row["sameBytes"] or (equal and row["differentChunks"]):
                sys.exit(f"Inconsistent byte comparison for {module}")


def cell(name, row):
    item = row[name]
    build = row["beam" if name == "dotnetBeam" else name]["build"]
    if build["exit"]:
        if name == "dotnetBeam":
            if "match" not in item:  # Historical reports did not score shared rejections.
                return "no image"
            return "shared reject" if item["match"] else "**unexpected rejection**"
        return "reject" if item["match"] else "**unexpected rejection**"
    if "excluded" in item:
        return "**excluded**"
    run = item["run"]
    if name == "otp":
        if not item["match"]:
            sys.exit("Invalid oracle run")
        if run["exit"] == 2:
            return "on_load refused"
        return "`" + re.search(r"^VALUE (.+)$", run["log"], re.M)[1] + "`"
    if item.get("match"):
        return "same"
    if "match" not in item or "match" not in row["otp"] or row["otp"]["build"]["exit"]:
        return "**accepted, run failed**" if run["exit"] else "**accepted**"
    return "**run failed**" if run["exit"] else "**different**"


print("# File compiler observations\n")
print("Each value implies compilation and execution. Same includes an expected load refusal.")
print("Reject means a matching compile diagnostic without an artifact. Shared reject uses the same BEAM compiler with no VM execution. See [raw results](report.json).\n")
print("| Module | OTP | C# on CLR | BEAM on ERTS | BEAM on .NET | BEAM bytes |")
print("|---|---|---|---|---|---|")
for module, row in report["rows"].items():
    validate(module, row)
    cells = [cell(k, row) for k in ("otp","clr","beam","dotnetBeam")]
    binary = "equal" if row.get("sameBytes") else ", ".join(row.get("differentChunks", [])) or "n/a"
    print("|", " | ".join([module, *cells, binary]), "|")
