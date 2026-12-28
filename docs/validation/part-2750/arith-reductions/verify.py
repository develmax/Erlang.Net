"""Replay exact reduction and result vectors on a prebuilt Erlang.Net runtime."""
from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ETS = HERE.parent / "ets-reductions"
sys.path[:0] = [str(ETS), str(HERE.parent / "seqgc")]
from host import stage
from run import environment, invoke, native, observe, require, save, sha

GROUPS = {
    "arithmetic": "small identity zero shifts positive negative reverse big_small small_big even_size cap",
    "edges": "guards shift_mirror exceptions spec",
    "carries": "power carry alias",
}


def compile_host(dotnet: Path, directory: Path, libraries: Path, env: dict) -> tuple[Path, dict]:
    project = stage(directory, HERE)
    output = directory / "build"
    command = [dotnet, "build", project, "-c", "Release", "--artifacts-path", output, "-m:1",
               "-p:UseSharedCompilation=false", "-p:BuildInParallel=false", "-p:NuGetAudit=false",
               f"-p:RuntimeAssemblies={libraries}"]
    invoke(command, project.parent, "build", env, 120)
    folder = output / "bin/Probe/release"
    files = {path.name: sha(path) for path in sorted(folder.glob("Erlang.*.dll"))}
    wanted = {f"Erlang.{name}.dll" for name in
              ("Beam.Format", "Runtime", "Runtime.Beam", "Otp.Stdlib", "Otp.Kernel", "Terms", "Serialization")}
    require(set(files) == wanted, "Unexpected set of Release libraries")
    require(all(sha(libraries / name) == value for name, value in files.items()), "Wrong build inputs")
    runner = folder / "Probe.dll"
    return runner, {"program": sha(HERE / "Program.cs"), "project": sha(project), "probe": sha(runner), "assemblies": files}


def compile_guest(group: dict, root: Path, compiler: Path, env: dict) -> tuple[Path, Path]:
    module = group["module"]
    source = HERE / (module + ".erl")
    image = root / (module + ".beam")
    oracle = root / "oracle.escript"
    original = (ETS / "oracle.escript").read_bytes()
    oracle.write_bytes(original.replace(b"arithmetic_work", module.encode()))
    require(sha(source) == group["source"] and sha(oracle) == group["oracle"], f"Changed source for {module}")
    invoke([compiler, "+deterministic", "-o", root, source], root, "erlc", native(env, 1, root), 45)
    require(sha(image) == group["image"], f"Changed guest for {module}")
    return image, oracle


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("dotnet", "otp", "assemblies", "output"):
        parser.add_argument(name, type=Path)
    parser.add_argument("--group", action="append", choices=GROUPS)
    args = parser.parse_args()
    selected = args.group or list(GROUPS)
    require(len(selected) == len(set(selected)), "Repeated selection")
    dotnet, otp, libraries = (p.resolve(strict=True) for p in (args.dotnet, args.otp, args.assemblies))
    require((otp / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1", "Expected OTP 29.2.1")
    suffix = ".exe" if os.name == "nt" else ""
    compiler, escript = (otp / "bin" / (tool + suffix) for tool in ("erlc", "escript"))
    definitions = json.loads((HERE / "cases.json").read_bytes())
    require(definitions.keys() == GROUPS.keys(), "Group list changed")
    require(sum(item["rows"] for g in definitions.values() for item in g["cases"].values()) == 7749,
            "Unexpected reference size")
    output = args.output.resolve()
    output.mkdir(parents=True)
    print("Evidence", output, flush=True)
    env = environment(dotnet, output)
    runner, info = compile_host(dotnet, output, libraries, env)
    report = {"otp": "29.2.1", "runner": info, "inputs": sha(HERE / "cases.json"), "groups": {}, "failures": []}
    result = output / "runs.json"
    for group in selected:
        directory = output / group
        directory.mkdir()
        fixture = definitions[group]
        image, oracle = compile_guest(fixture, directory, compiler, env)
        cases = {}
        row = report["groups"][group] = {"module": fixture["module"], "image": sha(image), "cases": cases}
        names = GROUPS[group].split()
        require(set(names) == set(fixture["cases"]), f"Changed profiles in {group}")
        row["expected"] = sum(fixture["cases"][name]["rows"] for name in names)
        for name in names:
            case = fixture["cases"][name]
            try:
                actual = cases[name] = observe(directory / name, name, case["rows"], env, dotnet, escript,
                                               image, oracle, runner)
                actual["originalOtp"] = actual["streams"]["otp1"] == case["otp"]
                if not actual["exact"] or not actual["originalOtp"]:
                    report["failures"].append([group, name])
            except (AssertionError, OSError, ValueError, subprocess.SubprocessError) as error:
                cases[name] = {"incomplete": type(error).__name__}
                report["failures"].append([group, name])
            save(result, report)
        for key in ("rows", "matchingValues", "matchingCharges"):
            row[key] = sum(item.get(key, 0) for item in cases.values())
        print(group, row["matchingValues"], "values", row["matchingCharges"], "charges of", row["expected"], flush=True)
    for key in ("expected", "rows", "matchingValues", "matchingCharges"):
        report[key] = sum(group[key] for group in report["groups"].values())
    for name, digest in info["assemblies"].items():
        require(sha(libraries / name) == sha(runner.parent / name) == digest, f"Changed assembly {name}")
    save(result, report)
    print("Total", report["rows"], "rows, failures", report["failures"])
    return int(bool(report["failures"]))


if __name__ == "__main__":
    raise SystemExit(main())
