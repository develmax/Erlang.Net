"""Recheck and summarize immutable matrix folders without writing machine paths."""
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from host import RESOURCES, controller, stage
import argparse
import hashlib
import json
import re

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("evidence", nargs="+", metavar="label=directory")
args = parser.parse_args()
if not __debug__: raise SystemExit("Use Python without -O")

def sha(file):
    return hashlib.sha256(file.read_bytes()).hexdigest()

def rows(path):
    line = path.read_text().splitlines()[0]
    hits = re.findall(r"\{(\d+),\{([0-9,]+)\},(empty|\{[0-9,\-]+\})\}", line)
    assert len(hits) == 35
    actual = {int(n):(list(map(int, info.split(","))), answer) for n, info, answer in hits}
    assert len(actual) == len(hits) and all(len(info) == 8 for info, _ in actual.values())
    return actual

def workers(path, subject):
    line = path.read_text().splitlines()[0]
    extra = r",\{([0-9,]+)\}" if subject in ("integer_arithmetic", "integer_pair", "integer_private", "integer_div_pair") else ""
    answer = r"(-?\d+)" if extra and subject != "integer_div_pair" else r"(empty|\{[0-9,\-]+\})"
    pattern = r"\{(\d+),\{([0-9,]+)\},\{([0-9,]+)\}" + extra + "," + answer + r"\}"
    hits = re.findall(pattern, line)
    actual = {int(n): [*(list(map(int, values.split(","))) for values in row[:-1]), row[-1]]
              for n,*row in hits}
    assert len(hits) == len(actual) and hits
    assert all(len(info) == 8 for row in actual.values() for info in row[:-1])
    expected = {"seq_big": {24}, "seq_fraction":{24}, "integer_identity":{10}, "integer_arithmetic":{30,32}, "integer_pair":{32}, "integer_private":{32}, "integer_div_pair":{30}}
    if subject in expected:
        assert len(hits) in expected[subject]
    return actual

def compare_workers(folder, mode, name, subject, details):
    native = workers(folder/f"otp1-{name}.stdout", subject)
    managed = workers(folder/f"{mode}-{name}.stdout", subject)
    assert list(native) == list(managed)
    keys = ["initial", "live", "after", "answer"] if subject in ("integer_arithmetic", "integer_pair", "integer_private", "integer_div_pair") else ["initial", "final", "answer"]
    details["rows"] = len(native)
    details["completeRows"] = sum(native[n] == managed[n] for n in native)
    details["matching"] = {key:sum(native[n][index] == managed[n][index] for n in native) for index,key in enumerate(keys)}
    diff = [n for n in native if native[n] != managed[n]]
    if diff:
        first = diff[0]
        details["different"] = diff
        details["firstDifference"] = {"row":first, "otp":native[first], "actual":managed[first]}
    assert (not diff) == details["passed"]

def summarize(folder):
    path = folder/"matrix.json"
    record = json.loads(path.read_text())
    artifacts = record.get("assemblies", record.get("runtime", {}))
    for key in ("Erlang.Runtime.dll", "Erlang.Runtime.Beam.dll", "Erlang.Otp.Stdlib.dll"):
        assert sha(controller(folder, record) / key) == artifacts[key]
    result = {key:record[key] for key in ("images", "program", "project", "probe", "source", "fixture", "sourceSha256", "image", "reserve", "driver", "preload") if key in record}
    result["runtime"] = {"core":artifacts["Erlang.Runtime.dll"], "beam":artifacts["Erlang.Runtime.Beam.dll"], "stdlib":artifacts["Erlang.Otp.Stdlib.dll"]}
    result["matrixDigest"] = sha(path)
    result["cases"] = {}
    for entry in record["cases"]:
        name = entry.get("name", entry.get("case"))
        assert name not in result["cases"]
        case = result["cases"][name] = {}
        for mode in ("otp1", "otp2", "mixed", "managed", "beam"):
            if mode not in entry and mode+"Failure" not in entry:
                continue
            digest = entry.get(mode+"Sha256")
            path = folder/f"{mode}-{name}.etf"
            assert (sha(path) if path.exists() else None) == digest
            passed = entry.get(mode) == "ok" and entry.get("exact", True if mode != "mixed" else False)
            if mode.startswith("otp"):
                assert entry.get(mode) == "ok" and digest == entry["otp1Sha256"]
                if mode == "otp1":
                    case["native"] = digest
                continue
            details = case[mode] = {"passed":passed, "termDigest":digest}
            if digest is not None:
                details["identicalEncoding"] = digest == case["native"]
            if entry.get("module") in ("integer_arithmetic", "integer_pair", "integer_private", "integer_div_pair", "seq_big", "integer_identity", "seq_fraction") and digest:
                compare_workers(folder, mode, name, entry["module"], details)
            if name in ("up", "down", "step") and "name" in entry and digest:
                observed = rows(folder/f"{mode}-{name}.stdout")
                native = rows(folder/f"otp1-{name}.stdout")
                assert observed.keys() == native.keys()
                details["completeRows"] = sum(observed[n]==native[n] for n in native)
                details["correctEndpoints"] = sum(observed[n][1]==native[n][1] for n in native)
            if name == "cancel" and digest:
                line = (folder/f"{mode}-cancel.stdout").read_text().splitlines()[0]
                details["observed"] = re.search(r"\{cancel,(\w+)\}",line).group(1)
            if not passed:
                lines = (folder/f"{mode}-{name}.stderr").read_text(errors="replace").splitlines()
                details["frameRefusal"] = any("BEAM frame or Y-register ownership is unsupported" in line for line in lines)
    return result

reports = {}
for item in args.evidence:
    label, directory = item.split("=",1)
    assert label not in reports
    reports[label] = summarize(Path(directory))
print(json.dumps(reports, indent=2))
