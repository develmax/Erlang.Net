"""Validate the original 24 signatures, live ledger and regression evidence."""
import json
from pathlib import Path
import sys

if len(sys.argv) != 2:
    raise SystemExit("check-divergences.py TEST_REPORT")
docs = Path(__file__).resolve().parents[3] / "docs"
registry = json.loads((docs / "remaining-work/divergences.json").read_bytes())
ledger = json.loads((docs / "mfa-compatibility.json").read_bytes())
tests = json.loads(Path(sys.argv[1]).read_bytes())


def require(ok, message):
    if not ok:
        raise SystemExit(message)


def signature(row):
    return row["module"], row["function"], row["arity"]


def index(rows, name):
    keyed = {signature(row): row for row in rows}
    require(len(keyed) == len(rows), f"Duplicate {name} signature")
    return keyed


original = {
    ("erlang", "process_info", 1), ("erlang", "process_info", 2),
    ("erlang", "statistics", 1), ("erlang", "system_flag", 2),
    ("erlang", "load_nif", 2), ("proc_lib", "init_p", 3), ("proc_lib", "init_p", 5),
    ("proc_lib", "hibernate", 3), ("proc_lib", "wake_up", 3)
}
original.update(("proc_lib", f, 5) for f in ("start", "start_link", "start_monitor"))
for a in range(2, 6):
    original.update({("erlang", "spawn_opt", a), ("erlang", "spawn_request", a), ("proc_lib", "spawn_opt", a)})
require(registry["tag"] == ledger["Tag"] and registry["commit"] == ledger["Commit"], "OTP identity")
inherited = index(registry["inherited"], "inherited")
additional = index(registry["additional"], "additional")
require(original == inherited.keys() and len(original) == 24, "Original signatures changed")
require(not inherited.keys() & additional.keys(), "Additional signature already inherited")
by_key = {(r["Module"], r["Function"], r["Arity"]): r["Status"] for r in ledger["Entries"]}
require(len(by_key) == len(ledger["Entries"]), "Duplicate ledger signature")
for key, status in by_key.items():
    if status == "Known differences":
        require(key in inherited or key in additional, f"Missing open signature {key}")
require(not tests.get("Listed") and tests["Failed"] == 0, "Passed test report required")
results = {case["Name"]: case["Status"] for case in tests["Tests"]}
require(len(results) == len(tests["Tests"]) == tests["Passed"], "Invalid test coverage")
for key, row in (inherited | additional).items():
    for field in ("otp", "erlangNet", "causeOrUnverifiedBoundary", "requiredChange", "regression",
                  "probe", "source", "fixStatus", "verification", "acceptance"):
        require(isinstance(row.get(field), str) and row[field].strip(), f"Missing {field} for {key}")
    require((docs / row["probe"]).is_file(), f"Missing probe for {key}")
    require(results.get(row["regression"]) == "Passed", f"Missing regression evidence for {key}")
    if key in inherited:
        require(row["ledgerStatus"] == by_key.get(key), f"Ledger mismatch for {key}")
        require(row["regression"] == f"mfa/{key[0]}:{key[1]}/{key[2]}", f"Wrong case for {key}")
        if row["ledgerStatus"] != "Verified compatible":
            require(row["fixStatus"] == "Open", f"Premature closure of {key}")
print(f"Validated {len(inherited)} inherited and {len(additional)} additional signatures")
print("Inherited open", sum(row["fixStatus"] == "Open" for row in inherited.values()))
