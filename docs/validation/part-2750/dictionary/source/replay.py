"""Capture native dictionary observations and compare managed calls on isolated assemblies."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parent
CASES = ("host", "observer", "collisions", "identifiers")
FIXTURES = {
    "input": "78FFA042465DE315CF3B6A2DA97B99C20E40E8CC69C57071D71F8E84111156FD",
    "expected": "66B46B0E32D606CBFBCD5CD2B541236902AAA477E64D52ECA682D97D15FD9236",
}
MODULES = ("Beam.Format", "Otp.Kernel", "Otp.Stdlib", "Runtime", "Serialization", "Terms")


def sha(file: Path) -> str:
    return hashlib.sha256(file.read_bytes()).hexdigest().upper()


def inventory(folder: Path, pattern: str) -> dict[str, str]:
    return {p.relative_to(folder).as_posix(): sha(p) for p in sorted(folder.glob(pattern)) if p.is_file()}


def save(file: Path, obj: object) -> None:
    file.write_text(json.dumps(obj, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")


def environment(output: Path) -> dict[str, str]:
    tmp = output / "tmp"
    tmp.mkdir()
    return dict(
        os.environ,
        TEMP=str(tmp),
        TMP=str(tmp),
        TMPDIR=str(tmp),
        DOTNET_PROCESSOR_COUNT="1",
        DOTNET_CLI_TELEMETRY_OPTOUT="1",
        DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true",
        DOTNET_NOLOGO="1",
        ERL_AFLAGS="",
        ERL_ZFLAGS="",
        ERL_CRASH_DUMP=str(tmp / "erl_crash.dump"),
    )


def run(
    argv: list, cwd: Path, env: dict, log: Path, timeout: int, codes: tuple[int, ...] = (0,)
) -> int:
    with log.open("xb") as out:
        status = subprocess.run(
            list(map(str, argv)),
            env=env,
            cwd=cwd,
            stdout=out,
            stderr=subprocess.STDOUT,
            timeout=timeout,
        ).returncode
    if status not in codes:
        raise RuntimeError(f"Exit {status}, see {log}")
    return status


def capture(args, output: Path, env: dict) -> int:
    escript = args.escript.resolve(strict=True)
    env["ERL_FLAGS"] = f"+S {args.schedulers}:{args.schedulers} +SDcpu 1 +SDio 1 +A 1"
    receipt = {
        "otp": "29.2.1",
        "escriptSha256": sha(escript),
        "captureSha256": sha(ROOT / "capture.escript"),
        "erlFlags": env["ERL_FLAGS"],
        "cases": {},
    }
    for case in args.case or CASES:
        target = output / case
        target.mkdir()
        log = target / "native.log"
        run([escript, ROOT / "capture.escript", target, case], target, env, log, 60)
        message = log.read_text(encoding="utf-8").strip()
        print(message, flush=True)
        if f"OTP 29.2.1 {case} schedulers {args.schedulers} " not in message:
            raise RuntimeError(f"Unexpected native runtime in {log}")
        digests = inventory(target, "*.etf")
        if case in ("host", "observer"):
            for name, expected in FIXTURES.items():
                if digests[name + ".etf"] != expected:
                    raise RuntimeError(f"Changed original {name} stream in {case}")
        receipt["cases"][case] = digests
    save(output / "native.json", receipt)
    return 0


def build(dotnet: Path, project: Path, output: Path, env: dict, *settings: str) -> None:
    config = output / "NuGet.Config"
    config.write_text("<configuration><packageSources><clear/></packageSources></configuration>", encoding="utf-8")
    common = [
        project,
        "--artifacts-path", output / "build",
        "-m:1",
        "-p:UseSharedCompilation=false",
        "-p:NuGetAudit=false",
        *settings,
    ]
    run([dotnet, "restore", *common, "--configfile", config, "--disable-parallel"],
        project.parent, env, output / "restore.log", 120)
    run([dotnet, "build", *common, "-c", "Release", "--no-restore"],
        project.parent, env, output / "build.log", 240)


def replay(args, output: Path, env: dict) -> int:
    dotnet = args.dotnet.resolve(strict=True)
    capture_dir = args.native.resolve(strict=True)
    oracle = json.loads((capture_dir / "native.json").read_text(encoding="utf-8"))
    if oracle["otp"] != "29.2.1" or oracle["captureSha256"] != sha(ROOT / "capture.escript"):
        raise ValueError("Use a fresh native capture from this script.")
    inputs = output / "inputs"
    inputs.mkdir()
    for module in MODULES:
        filename = f"Erlang.{module}.dll"
        original = args.assemblies / filename
        shutil.copyfile(original, inputs / filename)
    expected = inventory(inputs, "*.dll")
    build(dotnet, ROOT / "probe/Probe.csproj", output, env, f"-p:RuntimeAssemblies={inputs}")
    runner = output / "build/bin/Probe/release"
    if inventory(runner, "Erlang.*.dll") != expected:
        raise RuntimeError("Unexpected runtime dependencies in probe directory.")
    results = {
        "assemblies": expected,
        "nativeSha256": sha(capture_dir / "native.json"),
        "probe": inventory(ROOT / "probe", "*"),
        "checks": {},
    }
    passed = True
    for mode in args.mode or ("mixed", "strict"):
        for case in args.case or CASES:
            data = capture_dir / case
            if inventory(data, "*.etf") != oracle["cases"][case]:
                raise RuntimeError(f"Modified native input in {data}")
            target = output / mode / case
            target.mkdir(parents=True)
            code = run([dotnet, runner / "Probe.dll", data, target, mode], target, env, target / "probe.log", 90, (0, 1))
            report = json.loads((target / "report.json").read_text(encoding="utf-8"))
            if report["pass"] != (code == 0) or report["runtimeSha256"] != expected["Erlang.Runtime.dll"]:
                raise RuntimeError("Invalid probe result.")
            passed &= report["pass"]
            results["checks"][f"{mode}/{case}"] = {"exit": code, **report}
            save(output / "report.json", results)
            print(mode, case, report["groups"], [
                (s["name"], s["count"], s["mismatches"], s["identical"]) for s in report["summaries"]
            ], flush=True)
    return 0 if passed else 1


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)

    native = commands.add_parser("capture")
    native.add_argument("escript", type=Path)
    native.add_argument("--schedulers", type=int, default=1, choices=(1, 2))
    native.set_defaults(perform=capture)

    probe = commands.add_parser("probe")
    probe.add_argument("dotnet", type=Path)
    probe.add_argument("assemblies", type=Path)
    probe.add_argument("native", type=Path)
    probe.add_argument("--mode", action="append", choices=("mixed", "strict", "stripped"))
    probe.set_defaults(perform=replay)

    for command in (native, probe):
        command.add_argument("--case", action="append", choices=CASES)
        command.add_argument("output", type=Path)

    args = parser.parse_args()
    output = args.output.resolve()
    output.mkdir(parents=True)
    return args.perform(args, output, environment(output))


if __name__ == "__main__":
    sys.exit(main())
