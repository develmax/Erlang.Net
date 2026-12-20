"""Run after a Release build of Interop.slnx. No third party packages."""
import csv
import os
import shutil
import statistics
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent
OUT = ROOT / "Pure/obj/plans"
GENERATED = ROOT / "Pure/obj/Release/net10.0/generated/Generator/ListGenerator"
TRIALS = 5


def build(plan):
    value = {"scan": "false", "index": "true", "auto": "auto"}[plan]
    subprocess.run(["dotnet", "build", "Pure", "--no-dependencies", "--no-restore", "-c", "Release",
                    "-m:1", "-clp:ErrorsOnly", "-p:EmitCompilerGeneratedFiles=true",
                    f"-p:PureIndexJoins={value}"], cwd=ROOT, check=True)
    source = (GENERATED / "Prices.g.cs").read_text(encoding="utf-8-sig")
    if source.count("Dictionary<(string, int), int>") != (0 if plan == "scan" else 4):
        raise RuntimeError("Unexpected composite plan: " + plan)
    if source.count("Dictionary<(string, int, int), int>") != (0 if plan == "scan" else 1):
        raise RuntimeError("Unexpected triple plan: " + plan)
    if source.count("if (__UseIndex(") != (7 if plan == "auto" else 0):
        raise RuntimeError("Unexpected dynamic selection: " + plan)
    folder = OUT / plan
    folder.mkdir(exist_ok=True, parents=True)
    for name in ["Pure.dll", "Pure.deps.json", "Pure.runtimeconfig.json"]:
        shutil.copyfile(ROOT / "Pure/bin/Release/net10.0" / name, folder / name)


def measure(task, plans):
    rows = []
    for trial in range(TRIALS):
        for plan in plans[trial % len(plans):] + plans[:trial % len(plans)]:
            data = subprocess.check_output(["dotnet", str(OUT / plan / "Pure.dll"), task],
                cwd=ROOT, env=dict(os.environ, DOTNET_PROCESSOR_COUNT="4", DOTNET_TieredCompilation="0"), text=True)
            batch = [line.split(",")[1:] for line in data.splitlines() if line.startswith("cost,")]
            if len(batch) != (128 if task == "calibrate" else 140):
                raise RuntimeError(data[-500:])
            rows.extend([[trial + 1, plan, *values] for values in batch])
    with (OUT / (task + ".csv")).open("w", newline="", encoding="utf-8") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow("trial plan keys outer inner matches selected engine ns bytes repeats".split())
        writer.writerows(rows)


def fit():
    with (OUT / "calibrate.csv").open() as stream:
        rows = list(csv.DictReader(stream))
    for width in ("1", "2"):
        samples = {}
        for r in rows:
            if r["keys"] == width:
                key = int(r["outer"]), int(r["inner"])
                samples.setdefault(key, {}).setdefault(r["plan"], []).append(float(r["ns"]))
        data = [(n, m, statistics.median(t["scan"]), statistics.median(t["index"]))
                for (n, m), t in samples.items()]

        def cost(build, probe):
            return sum((idx if n*m >= build*m + probe*n else scan) / min(idx, scan)
                       for n, m, scan, idx in data) / len(data) - 1

        candidates = [(cost(a, b), a, b) for a in range(1, 65) for b in range(1, 65)]
        print(width, "best mean regret, build, probe:", min(candidates), sorted(candidates)[:6])
        for n in sorted({r[0] for r in data}):
            print(n, " ".join(f"{scan/idx:.2f}" for x, m, scan, idx in data if x == n))


def summarize():
    with (OUT / "validate.csv").open() as stream:
        rows = list(csv.DictReader(stream))
    assert len(rows) == 2100 and min(int(r["repeats"]) for r in rows) >= 8
    output = []
    for width, build, probe in [(1, 6, 3), (2, 9, 7)]:
        for n in [3, 12, 24, 48, 96, 1024, 32768]:
            for m in [5, 12, 24, 48, 128]:
                cell = [r for r in rows if (int(r["keys"]), int(r["outer"]), int(r["inner"])) == (width, n, m)]
                assert len({r["matches"] for r in cell}) == 1
                choice = "index" if n * m >= build * m + probe * n else "scan"
                assert {r["selected"] for r in cell if r["plan"] == "auto"} == {choice}
                values = [width, n, m, cell[0]["matches"], choice]
                for plan, engine in [("scan", "pure"), ("index", "pure"), ("auto", "pure"), ("auto", "linq")]:
                    batch = [r for r in cell if r["plan"] == plan and r["engine"] == engine]
                    assert len(batch) == TRIALS
                    values.append(statistics.median(float(r["ns"]) for r in batch))
                    values.append(statistics.median(int(r["bytes"]) for r in batch))
                output.append(values)
    with (OUT / "summary.csv").open("w", newline="") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow("keys outer inner matches choice scan_ns scan_b index_ns index_b auto_ns auto_b join_ns join_b".split())
        writer.writerows(output)


if __name__ == "__main__":
    task = sys.argv[1]
    if task == "fit":
        fit()
    elif task in ("calibrate", "validate"):
        plans = ["scan", "index"]
        if task == "validate":
            plans.append("auto")
        try:
            build("scan")
            build("index")
        finally:
            build("auto")
        measure(task, plans)
        if task == "calibrate":
            fit()
        else:
            summarize()
    else:
        raise SystemExit("Choose calibrate, fit or validate")
