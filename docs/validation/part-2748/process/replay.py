"""Replay the Part 2748 process probes against two explicit Release directories."""
from argparse import ArgumentParser
from hashlib import sha256
from pathlib import Path
import json
import os
import subprocess
import sys

here = Path(__file__).resolve().parent
root = here.parents[3]
profiles = {
    "proclife": (),
    "prochib": (),
    "procqueue": (),
    "queue-0": ("--frame", "0"),
    "queue-1": ("--frame", "1"),
    "procbudget": (),
    "detail": ("--profile", "detail"),
    "settled": ("--profile", "settled"),
    "physical": ("--profile", "physical"),
    "source": ("--raw", "source"),
    "metadata": ("--raw", "metadata"),
    "dynamic": ("--raw", "dynamic"),
    "inline": (),
    "hibbeam": (),
    "otphib": (),
    "min_heap_size": ("--case", "min_heap_size"),
    "basic": ("--case", "basic"),
    "dynamic_call": ("--case", "dynamic_call"),
}
parser = ArgumentParser(description=__doc__)
for arg in ("dotnet", "otp", "checkout", "mixed", "stripped", "output"):
    parser.add_argument(arg, type=Path)
parser.add_argument("profiles", nargs="+", choices=list(profiles))
args = parser.parse_args()
if not __debug__ or len(set(args.profiles)) != len(args.profiles):
    parser.error("Run without -O and select each profile once")
host, otp, checkout, mixed, stripped = (p.resolve(strict=True) for p in
                                       (args.dotnet, args.otp, args.checkout, args.mixed, args.stripped))
assert (otp / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1"
output = args.output.resolve()
output.mkdir(exist_ok=False, parents=True)
engine = "Erlang.Runtime.Beam.dll"
runtime = "Erlang.Runtime.dll"
env = dict(os.environ, DOTNET_ROOT=str(host.parent), PATH=str(host.parent) + os.pathsep + os.environ["PATH"],
           DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", MSBUILDDISABLENODEREUSE="1",
           ErlangValidation2747="true", ErlangValidationMixed=str(mixed), ErlangValidationStripped=str(stripped))


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def assemblies(directory):
    return {p.name: digest(p) for p in sorted(directory.glob("Erlang.*.dll"))}


before = dict(mixed=assemblies(mixed), stripped=assemblies(stripped))
assert engine in before["mixed"] and engine not in before["stripped"]
assert not any(stripped.rglob("*.beam")) and before["mixed"][runtime] != before["stripped"][runtime]


def validate(files, strict):
    expected = before["stripped" if strict else "mixed"]
    assert runtime in files and (engine in files) != strict
    assert all(expected.get(k) == v.lower() for k, v in files.items())


def run(name):
    flags = profiles[name]
    if name == "hibbeam":
        script = here / name / "verify.py"
        arguments = [otp, root / "tests/Erlang.Tests/Resources/Beam", output]
    elif name in ("inline", "otphib", "min_heap_size", "basic", "dynamic_call"):
        script = here / ("inline" if name == "inline" else "otphib") / "run.py"
        arguments = [host, otp, *([] if name == "inline" else [checkout]), mixed, *flags]
    else:
        directory = {"--raw": "prochib", "--frame": "procqueue", "--profile": "procbudget"}.get(
            flags[0] if flags else "", name)
        script = here / directory / "run.py"
        arguments = [host, otp / "bin/escript.exe", "--strict", "--build-workers", "1", *flags]
    log = output / (name + ".log")
    with log.open("xb") as stream:
        result = subprocess.run([sys.executable, "-B", "-u", script, *arguments], env=env, cwd=root,
                                stdout=stream, stderr=subprocess.STDOUT, timeout=1800)
    if result.returncode:
        raise ValueError(f"{name} exited with {result.returncode}. Inspect {log}")
    location, = [s[5:] for s in log.read_text(encoding="utf-8").splitlines() if s.startswith("Logs ")]
    work = Path(location).resolve(strict=True)
    assert work.is_relative_to(output if name == "hibbeam" else root / "artifacts")
    source = work / ("digests.json" if name == "hibbeam" else "matrix.json")
    matrix = json.loads(source.read_bytes())
    if name == "hibbeam":
        assert matrix["otp1"] == matrix["otp2"] and matrix["purge1"] == matrix["purge2"]
    elif name in ("inline", "otphib", "min_heap_size", "basic", "dynamic_call"):
        validate(matrix["runtime" if name == "inline" else "assemblies"], False)
        assert len(matrix["cases"]) == {"inline": 10, "otphib": 5}.get(name, 1)
        if name == "inline":
            print("inline exact", sum(bool(r["exact"]) for r in matrix["cases"]), "of 10")
    else:
        assert len(matrix) == 6
        assert {(row["lane"], row["workers"]) for row in matrix} == {
            (lane, n) for lane in ("strict", "managed", "beam") for n in (1, 2)}
        for row in matrix:
            assert "failure" not in row and row["proof"] and row["configuration"] == "Release"
            validate(row["assemblies"], row["lane"] == "strict")
        assert not any((work / "strict").rglob("*.beam"))
    assert before == dict(mixed=assemblies(mixed), stripped=assemblies(stripped))
    (output / (name + ".json")).write_bytes(source.read_bytes())
    print(name, work, digest(source), flush=True)


failed = []
for profile in args.profiles:
    try:
        run(profile)
    except (AssertionError, OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
        print(profile, "failed", repr(error), flush=True)
        failed.append(profile)
if failed:
    raise SystemExit("Failed profiles " + ", ".join(failed))
