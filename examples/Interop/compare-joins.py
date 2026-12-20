"""Build the same Pure module twice. Run from examples/Interop with Python 3."""
import csv
import os
import sys
import re
import shutil
import statistics
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parent
OUT = ROOT / "Pure/obj/joins"
GENERATED = ROOT / "Pure/obj/Release/net10.0/generated/Generator/ListGenerator"
TRIALS = 5
SHORT = "--short" in sys.argv


def build(indexed):
    plan = "index" if indexed else "scan"
    subprocess.run([
        "dotnet", "build", "Pure", "-c", "Release", "-m:1", "-clp:ErrorsOnly",
        "-p:BuildInParallel=false", "-p:EmitCompilerGeneratedFiles=true",
        f"-p:PureIndexJoins={str(indexed).lower()}",
    ], cwd=ROOT, check=True)
    for module, expected in [("Invoices", {"Lines"}), ("KeyCases", {"Pairs", "Right", "Names"})]:
        source = (GENERATED / (module + ".g.cs")).read_text(encoding="utf-8-sig")
        found = set()
        for line in source.splitlines():
            if line.startswith("public static partial ") and " @" in line:
                method = line.split(" @", 1)[1].split("(", 1)[0]
            if "__heads = null!" in line:
                found.add(method)
        if found != (expected if indexed else set()):
            raise RuntimeError(f"{plan}: unexpected joins in {module}: {found}")
    folder = OUT / plan
    folder.mkdir(exist_ok=True, parents=True)
    for name in ["Pure.dll", "Pure.deps.json", "Pure.runtimeconfig.json"]:
        shutil.copyfile(ROOT / "Pure/bin/Release/net10.0" / name, folder / name)


def run(plan, mode, trial):
    env = dict(os.environ, DOTNET_PROCESSOR_COUNT="4")
    if mode == "fixed":
        env["DOTNET_TieredCompilation"] = "0"
    else:
        env.pop("DOTNET_TieredCompilation", None)
    text = subprocess.check_output(
        ["dotnet", str(OUT / plan / "Pure.dll"), "invoices" if SHORT else "joins", "154"], cwd=ROOT, env=env, text=True)
    seen = 0
    for line in text.splitlines():
        if line.startswith("orders="):
            sizes = tuple(map(int, re.findall(r"\d+", line)))
            if sizes not in {(1024, 5, 976 if SHORT else 3906, 555, 3968754),
                             (32768, 5, 30 if SHORT else 160, 18266, 138435171),
                             (32768, 128, 6 if SHORT else 160, 18266, 138435171)}:
                raise RuntimeError(line)
        if "us/op" in line:
            label, us, _, size, _ = line.rsplit(" ", 4)
            seen += 1
            yield (mode, trial, plan, *sizes, label, float(us.replace(",", ".")), int(size))
    if seen != (15 if SHORT else 6):
        raise RuntimeError(text)


if __name__ == "__main__":
    try:
        build(False)
        build(True)
    finally:
        subprocess.run(["dotnet", "build", "Pure", "-c", "Release", "-m:1",
                        "-p:BuildInParallel=false", "-clp:ErrorsOnly"], cwd=ROOT, check=True)
    rows = []
    for mode in ("default", "fixed"):
        for trial in range(1, TRIALS + 1):
            for plan in (("scan", "index") if trial % 2 else ("index", "scan")):
                rows.extend(run(plan, mode, trial))
    with (OUT / ("short.csv" if SHORT else "runs.csv")).open("w", newline="", encoding="utf-8") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow("mode trial plan orders rates repeats lines sum operation us bytes".split())
        writer.writerows(rows)
    for mode in ("default", "fixed"):
        for count, rates in ((1024, 5), (32768, 5), (32768, 128)):
            for plan, label in (("scan", "Pure lines"), ("index", "Pure lines"), ("index", "LINQ Join")):
                batch = [r for r in rows if (r[0], r[2], r[3], r[4], r[8]) == (mode, plan, count, rates, label)]
                print(mode, count, rates, plan, label, *(statistics.median(r[i] for r in batch) for i in (9, 10)))
