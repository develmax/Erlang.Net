"""Validate raw evidence and print median tables."""
import json
from pathlib import Path
from statistics import median
import sys

root = Path(sys.argv[1])
data = json.loads((root/"raw.json").read_text())
trials = data["trials"]
assert len(trials) == 3
print("Roslyn batch ms", [t["build"]/1e6 for t in trials])
for name in ("conditional", "plain", "repeated", "river"):
    rows = [t["rows"][name] for t in trials]
    for r in rows:
        assert r["clr"]["etf"] == r["otp"]["etf"] == rows[0]["otp"]["etf"]
        assert r["otp"]["calls"] == data["otpN"] + 1
        assert [s["stage"] for s in r["clr"]["samples"]] == ["registry", "invoke", "body", "literal"]

    def med(fn, divisor=1):
        return round(median(fn(r) for r in rows)/divisor, 3)

    print(name, med(lambda r:r["cli"], 1e6), med(lambda r:r["otpCompile"], 1e6),
          med(lambda r:r["clr"]["load"], 1e6), med(lambda r:r["otp"]["load"], 1e6),
          med(lambda r:r["clr"]["cold"], 1e6), med(lambda r:r["otp"]["cold"]),
          med(lambda r:r["otp"]["hot"], data["otpN"]),
          med(lambda r:r["otp"]["words"]*r["otp"]["wordSize"], data["otpN"]))
    for i in range(4):
        print(rows[0]["clr"]["samples"][i]["stage"],
              med(lambda r:r["clr"]["samples"][i]["ns"], data["clrN"]*1000),
              med(lambda r:r["clr"]["samples"][i]["bytes"], data["clrN"]))
    counts = json.loads((root/(name+".json")).read_text())
    total = sum(counts.values())
    assert total > 0
    print(total, sorted(counts.items(), key=lambda p:-p[1])[:3])
    for prefix in ("Erlang.Compiler.", "Erlang.Compiler.Execution"):
        n = sum(v for k,v in counts.items() if k.startswith(prefix))
        print(prefix, n, round(n*100/total, 2))
