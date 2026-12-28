"""Replay selected OTP 29.2.1 probes on the same two Release builds and verify DLL identity."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys

here = Path(__file__).resolve().parent
root = here.parents[2]
suites = {
    "managed": [],
    "flagaudit": ["--include-open", "--unbound"],
    "cpu-binding": [],
    "clock-flag": ["--observe-correction"],
    "cputopology": [],
    "scheduler-flag": [],
    "scheduler": ["--source", "{otp}"],
    "schedstats": [],
    "statistics": ["--reductions", "--trace-io"],
    "erltracer": [],
    "seq-trace": ["{otp}"],
    "trace-word": ["{otp}"],
    "reset-seq": ["{otp}"],
    "kernel-refc": ["{otp}", "--process-memory"],
    "abandon": ["--strict"],
    "procstart": ["--strict"],
    "spawn": ["--strict", "--capacity"],
    "capacity": [],
    "minflags": ["--strict"],
    "minflags-uncontrolled": ["--strict", "--uncontrolled"],
    "contextreds": ["--require-exact-costs"],
    "dirtycontext": [],
    "fconv": [],
    "memory": [],
    "flagaudit-owners": ["--include-open", "--unbound", "--owners"],
}
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path)
parser.add_argument("escript", type=Path)
parser.add_argument("checkout", type=Path, help="OTP repository with tag OTP-29.2.1")
parser.add_argument("mixed", type=Path, help="Full Release test output")
parser.add_argument("stripped", type=Path, help="Separate Kernel build with managed/NoOriginal.targets")
parser.add_argument("output", type=Path, help="New local receipt directory")
parser.add_argument("suites", nargs="+", choices=sorted(suites))
args = parser.parse_args()
if not __debug__ or len(set(args.suites)) != len(args.suites):
    raise SystemExit("Use Python without -O and specify each profile once")
host, escript, otp, mixed, stripped = (p.resolve(strict=True) for p in
                                      (args.dotnet, args.escript, args.checkout, args.mixed, args.stripped))
out = args.output.resolve()
out.mkdir(exist_ok=False, parents=True)
beam = "Erlang.Runtime.Beam.dll"
runtime = "Erlang.Runtime.dll"
shared = {runtime, "Erlang.Beam.Format.dll", "Erlang.Terms.dll", "Erlang.Serialization.dll",
          "Erlang.Otp.Kernel.dll", "Erlang.Otp.Stdlib.dll"}


def digest(file):
    return hashlib.sha256(file.read_bytes()).hexdigest()


def dependencies(folder):
    return {p.name: digest(p) for p in sorted(folder.glob("Erlang.*.dll"))}


before = {k: dependencies(folder) for k, folder in (("mixed", mixed), ("stripped", stripped))}
if not shared <= before["stripped"].keys() or beam in before["stripped"] or any(stripped.rglob("*.beam")):
    raise SystemExit("Unexpected stripped output")
if not shared | {beam, "Erlang.Tests.dll"} <= before["mixed"].keys():
    raise SystemExit("Incomplete mixed output")
if before["mixed"][runtime] == before["stripped"][runtime]:
    raise SystemExit("Expected a separately built runtime without embedded helpers")
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_NOLOGO="true", DOTNET_CLI_TELEMETRY_OPTOUT="1",
           PATH=str(host.parent) + os.pathsep + os.environ["PATH"], ErlangValidation2747="true",
           ErlangValidationMixed=str(mixed), ErlangValidationStripped=str(stripped))
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")


def inspect(work):
    folders = sorted({p.parent for p in work.rglob(runtime)
                      if "bin" in p.relative_to(work).parts and "obj" not in p.relative_to(work).parts})
    builds = {}
    for folder in folders:
        files = dependencies(folder)
        mode = "mixed" if beam in files else "stripped"
        expected = before[mode]
        if not all(expected.get(k) == h for k, h in files.items()):
            raise ValueError(f"Unexpected DLL in {folder}")
        if mode == "stripped" and any(folder.rglob("*.beam")):
            raise ValueError(f"Unexpected BEAM file in {folder}")
        builds[folder.relative_to(work).as_posix()] = dict(profile=mode, hashes=files)
    return builds


def run(name):
    directory = {"minflags-uncontrolled": "minflags", "flagaudit-owners": "flagaudit"}.get(name, name)
    script = here / directory / "run.py"
    command = [sys.executable, "-B", "-u", str(script)]
    flags = [s.format(otp=otp) for s in suites[name]]
    if name == "memory":
        work = out / "memory"
        command += [mixed, host, escript, work]
    else:
        command += [host, escript, *flags]
    log = out / (name + ".log")
    with log.open("xb") as stream:
        result = subprocess.run(command, cwd=root, env=env, stdout=stream, stderr=subprocess.STDOUT, timeout=3600)
    lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
    if name != "memory":
        match = next((m for s in lines if (m := re.match(r"(?:Local logs|Logs) (.+)", s))), None)
        if not match:
            raise ValueError(f"No local logs for {name}. See {log}")
        work = Path(match[1]).resolve(strict=True)
        if not work.is_relative_to(root / "artifacts"):
            raise ValueError("Unexpected log location")
    print(name, "exit", result.returncode, work, flush=True)
    builds = inspect(work)
    if not builds and result.returncode == 0:
        raise ValueError(f"No matching probe assemblies in {work}")
    if before["mixed"] != dependencies(mixed) or before["stripped"] != dependencies(stripped):
        raise ValueError("Release output changed")
    return dict(exit=result.returncode, arguments=suites[name], launcher=digest(script),
                builds=builds, logSha256=digest(log))


report = dict(assemblies=before, results={})
for key in args.suites:
    try:
        report["results"][key] = run(key)
    except (OSError, subprocess.SubprocessError, ValueError) as error:
        print(key, error, file=sys.stderr, flush=True)
        report["results"][key] = dict(exit=None, error=type(error).__name__)
    (out / "receipt.json").write_bytes((json.dumps(report, indent=2) + "\n").encode())
failed = [k for k, v in report["results"].items() if v["exit"] != 0]
if failed:
    raise SystemExit("Inspect failed suites: " + ", ".join(failed))
