"""Replay ETS and reverse reduction observations against OTP 29.2.1 and a Release runtime."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

from terms import decode

HERE = Path(__file__).resolve().parent
PROJECT = HERE.parents[1] / "part-2748/process/inline/Probe.csproj"
INPUTS = json.loads((HERE / "inputs.json").read_text(encoding="utf-8"))
GROUPS = INPUTS["groups"]


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def save(path: Path, value: dict) -> None:
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8", newline="\n")


def require(value, message: str) -> None:
    if not value:
        raise ValueError(message)


def invoke(command: list, directory: Path, label: str, env: dict, seconds: int) -> None:
    with (directory / (label + ".stdout")).open("xb") as stdout, (directory / (label + ".stderr")).open("xb") as stderr:
        subprocess.run(command, cwd=directory, env=env, stdout=stdout, stderr=stderr, stdin=subprocess.DEVNULL,
                       timeout=seconds, check=True)


def native(env: dict, schedulers: int, folder: Path) -> dict:
    return dict(env, ERL_FLAGS=f"+S {schedulers}:{schedulers} +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency",
                ERL_CRASH_DUMP=str(folder / f"otp{schedulers}.dump"))


def environment(dotnet: Path, root: Path) -> dict:
    temp = root / "tmp"
    temp.mkdir()
    env = dict(os.environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="1",
               MSBUILDDISABLENODEREUSE="1", DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
               TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
    for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME", "ERL_COMPILER_OPTIONS"):
        env.pop(key, None)
    return env


def build(dotnet: Path, libraries: Path, out: Path, env: dict) -> tuple[Path, dict]:
    host = out / "host"
    host.mkdir()
    for file in (HERE / "Program.cs", PROJECT):
        shutil.copyfile(file, host / file.name)
    for name in ("Directory.Build.props", "Directory.Build.targets"):
        (host / name).write_text("<Project/>\n", encoding="utf-8")
    config = host / "NuGet.Config"
    config.write_text("<configuration><packageSources><clear/></packageSources></configuration>\n", encoding="utf-8")
    options = [host / PROJECT.name, "--artifacts-path", host / "build", "-m:1", "-p:UseSharedCompilation=false",
               "-p:BuildInParallel=false", "-p:NuGetAudit=false", f"-p:RuntimeAssemblies={libraries}"]
    invoke([dotnet, "restore", *options, "--configfile", config], host, "restore", env, 120)
    invoke([dotnet, "build", *options, "-c", "Release", "--no-restore"], host, "build", env, 120)
    folder = host / "build/bin/Probe/release"
    files = {p.name: sha(p) for p in sorted(folder.glob("Erlang.*.dll"))}
    required = {f"Erlang.{name}.dll" for name in
                ("Runtime", "Runtime.Beam", "Beam.Format", "Terms", "Serialization", "Otp.Stdlib", "Otp.Kernel")}
    require(required.issubset(files), "Missing Release assemblies")
    require(all(digest == sha(libraries / name) for name, digest in files.items()), "Unexpected assembly substitution")
    runner = folder / "Probe.dll"
    return runner, {"program": sha(HERE / "Program.cs"), "project": sha(PROJECT), "probe": sha(runner), "assemblies": files}


def prepare(module: str, root: Path, compiler: Path, env: dict) -> tuple[Path, Path, dict]:
    folder = root / module
    folder.mkdir()
    source = HERE / "guests" / (module + ".erl")
    image = folder / (module + ".beam")
    oracle = folder / "oracle.escript"
    oracle.write_bytes((HERE / "oracle.escript").read_bytes().replace(b"arithmetic_work", module.encode()))
    invoke([compiler, "+deterministic", "-o", folder, source], folder, "erlc", native(env, 1, folder), 45)
    digests = {"source": sha(source), "image": sha(image), "oracle": sha(oracle)}
    require(digests == INPUTS["fixtures"][module], f"Changed source, caller image or native controller for {module}")
    return image, oracle, digests


def read(path: Path, size: int) -> tuple[list, dict]:
    data = decode(path)
    require(len(data) == len({index for index, _ in data}), "Duplicate outer key")
    rows = {}
    for index, samples in data:
        for operation, cost, value in samples:
            name = "/".join(operation) if isinstance(operation, tuple) else operation
            key = index, name
            require(key not in rows and type(cost) is int and cost >= 0, f"Invalid cost or repeated key {key}")
            rows[key] = cost, value
    require(len(rows) == size, f"Observed {len(rows)} rows, expected {size}")
    return data, rows


def compare(reference: dict, rows: dict) -> dict:
    require(reference.keys() == rows.keys(), "Operation set changed")
    charges = []
    values = []
    for key, (cost, expected) in reference.items():
        actual, value = rows[key]
        if cost != actual:
            charges.append([*key, cost, actual])
        if expected != value:
            values.append(key)
    return {"matchingCharges": len(rows) - len(charges), "matchingValues": len(rows) - len(values),
            "differentCharges": charges, "differentValues": values}


def observe(directory: Path, case: str, size: int, env: dict, dotnet: Path, escript: Path,
            image: Path, oracle: Path, runner: Path) -> dict:
    directory.mkdir()
    streams = {}
    for count in (1, 2):
        tag = f"otp{count}"
        dest = directory / (tag + ".etf")
        invoke([escript, oracle, image.parent, case, dest], directory, tag, native(env, count, directory), 70)
        streams[tag] = sha(dest)
    first, rows = read(directory / "otp1.etf", size)
    second, repeat = read(directory / "otp2.etf", size)
    dest = directory / "net.etf"
    invoke([dotnet, runner, image, case, dest], directory, "net", dict(env, PATH=""), 120)
    actual, managed = read(dest, size)
    streams["net"] = sha(dest)
    exact = streams["otp1"] == streams["otp2"] == streams["net"] and first == second == actual
    return {"rows": size, "exact": exact, "streams": streams, "schedulerComparison": compare(rows, repeat),
            **compare(rows, managed)}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("dotnet", "otp", "assemblies", "output"):
        parser.add_argument(name, type=Path)
    parser.add_argument("--group", choices=GROUPS, action="append")
    args = parser.parse_args()
    groups = args.group or [name for name in GROUPS if name != "parallel"]
    require(len(set(groups)) == len(groups), "Repeated profile")
    dotnet, otp, libraries = (p.resolve(strict=True) for p in (args.dotnet, args.otp, args.assemblies))
    require((otp / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1", "Expected OTP 29.2.1")
    suffix = ".exe" if os.name == "nt" else ""
    compiler, escript = (otp / "bin" / (name + suffix) for name in ("erlc", "escript"))
    out = args.output.resolve()
    out.mkdir(parents=True)
    print("Evidence", out, flush=True)
    env = environment(dotnet, out)
    runner, info = build(dotnet, libraries, out, env)
    report = {"otp": "29.2.1", "inputs": sha(HERE / "inputs.json"), "runner": info, "groups": {}}
    images = {}
    failures = []
    for name in groups:
        definition = GROUPS[name]
        module = definition["module"]
        if module not in images:
            images[module] = prepare(module, out, compiler, env)
        image, oracle, digests = images[module]
        cases = {}
        group = report["groups"][name] = {"module": module, "inputs": digests, "cases": cases}
        folder = out / name
        folder.mkdir()
        for case, count in definition["cases"].items():
            try:
                row = cases[case] = observe(folder / case, case, count, env, dotnet, escript, image, oracle, runner)
                if not row["exact"]:
                    failures.append((name, case))
            except (AssertionError, ValueError, OSError, subprocess.SubprocessError) as error:
                cases[case] = {"incomplete": type(error).__name__}
                failures.append((name, case))
            save(out / "runs.json", report)
        for key in ("rows", "matchingCharges", "matchingValues"):
            group[key] = sum(row.get(key, 0) for row in cases.values())
        print(name, group["matchingCharges"], "charges", group["matchingValues"], "values of", group["rows"], flush=True)
    for key in ("rows", "matchingCharges", "matchingValues"):
        report[key] = sum(row[key] for row in report["groups"].values())
    report["failures"] = failures
    for name, digest in info["assemblies"].items():
        require(sha(libraries / name) == sha(runner.parent / name) == digest, f"Changed assembly {name}")
    save(out / "runs.json", report)
    print("Total", report["rows"], "rows, failed cases", failures)
    return int(bool(failures))


if __name__ == "__main__":
    sys.exit(main())
