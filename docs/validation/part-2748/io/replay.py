"""Run linked or physically stripped file, compression and random-number contracts."""
from argparse import ArgumentParser
from hashlib import sha256
from pathlib import Path
import json
import os
import subprocess
import sys

here = Path(__file__).resolve().parent
root = here.parents[3]
parser = ArgumentParser(description=__doc__)
parser.add_argument("mode", choices=("linked", "pure"))
parser.add_argument("dotnet", type=Path)
parser.add_argument("otp", type=Path, help="Windows OTP 29.2.1 root")
parser.add_argument("checkout", type=Path, help="OTP Git checkout with OTP-29.2.1 tag")
parser.add_argument("input", type=Path, help="Release output directory, or stripped source root for pure")
parser.add_argument("output", type=Path, help="New receipt directory")
parser.add_argument("modules", nargs="+", choices=(
    "file", "filelib", "rand", "rand-local", "relative-position", "delayed", "compressed", "zlib", "ram-file"))
args = parser.parse_args()
if not __debug__ or len(set(args.modules)) != len(args.modules):
    parser.error("Use Python without -O and supply each module only once")
pure = args.mode == "pure"
if pure and "rand-local" in args.modules:
    parser.error("The separate compiled rand caller requires linked mode")
host, otp, checkout, source = (p.resolve(strict=True) for p in (args.dotnet, args.otp, args.checkout, args.input))
assert (otp / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1"
assert subprocess.check_output(["git", "-C", checkout, "rev-parse", "OTP-29.2.1^{commit}"]).strip() == (
    b"6c3c93a67d57d665c2fe204fcf587cb22eaf328f")
target = here.parents[1] / "part-2747/managed/NoOriginal.targets"
output = args.output.resolve()
output.mkdir(exist_ok=False, parents=True)
env = dict(os.environ, DOTNET_ROOT=str(host.parent), PATH=str(host.parent) + os.pathsep + os.environ["PATH"],
           DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", MSBUILDDISABLENODEREUSE="1")
if pure:
    assert not (source / "src/Otp/Original").exists() and not (source / "src/Runtime/Erlang.Runtime.Beam").exists()
    assert not any(source.rglob("*.beam"))


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def run(name):
    guest = name == "rand-local"
    script = here / name / ("guest.py" if guest else "run.py")
    if guest:
        params = [host, otp, source]
    else:
        params = [args.mode, host, otp, *([target, source] if pure else [source, checkout])]
    log = output / (name + ".log")
    with log.open("xb") as stream:
        job = subprocess.run([sys.executable, "-B", "-u", script, *params], env=env, cwd=root,
                             stdout=stream, stderr=subprocess.STDOUT, timeout=3600)
    if job.returncode:
        raise ValueError(f"Exit {job.returncode} in {log}")
    work = Path(log.read_text(encoding="utf-8", errors="replace").splitlines()[0]).resolve(strict=True)
    assert work.is_relative_to(root / "artifacts")
    receipt = work / ("guest.json" if guest else args.mode + ".json")
    data = json.loads(receipt.read_bytes())
    if guest:
        assert data["Managed.etf"] == data["Beam.etf"] == data["rand_guest.etf"]
        files = {k: v for k, v in data.items() if k.endswith(".dll")}
    else:
        routes = {"Pure"} if pure else ({"Managed"} if name == "zlib" else {"Managed", "Beam"})
        assert data["mode"] == args.mode and set(data["routes"]) == routes
        assert all(data["routes"].values())
        files = data["inputs"]
    assert "Erlang.Runtime.dll" in files and ("Erlang.Runtime.Beam.dll" in files) != pure
    if pure:
        assert data["targets"] == digest(target) and not any((work / "build").rglob("*.beam"))
    else:
        assert all(Path(k).name == k and digest(source / k) == value for k, value in files.items())
    (output / (name + ".json")).write_bytes(receipt.read_bytes())
    print(name, work, digest(receipt), flush=True)


failed = []
for name in args.modules:
    try:
        run(name)
    except (AssertionError, OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
        print(name, "failed", repr(error), flush=True)
        failed.append(name)
if failed:
    raise SystemExit("Failed modules " + ", ".join(failed))
