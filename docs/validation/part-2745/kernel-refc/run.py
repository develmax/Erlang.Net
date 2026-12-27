"""Compare kernel_refc C# and original backends with the pinned OTP runtime."""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tempfile


def check(args, log, env, cwd):
    proc = subprocess.run(args, cwd=cwd, env=env, capture_output=True, timeout=600)
    (work / f"{log}.stdout").write_bytes(proc.stdout)
    (work / f"{log}.stderr").write_bytes(proc.stderr)
    if proc.returncode != 0:
        print(proc.stdout[-1500:].decode(errors="replace"), proc.stderr[-2000:].decode(errors="replace"))
        proc.check_returncode()
    return proc.stdout


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def validate(output, label, suite=True):
    expected = f"ok {label} exports=8 callbacks=40 live=19 clients=12"
    if suite:
        expected += " kernel_SUITE:refc/1=ok"
    lines = output.decode("utf-8").splitlines()
    if len(lines) != 2 or not lines[0].startswith("heap_total_stack_memory ") or lines[1] != expected:
        raise AssertionError(lines)
    print(*lines, sep="\n", flush=True)


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path, help="Repository SDK host")
parser.add_argument("escript", type=Path, help="OTP 29.2.1 escript")
parser.add_argument("checkout", type=Path, help="Local git repository containing OTP-29.2.1")
parser.add_argument("--process-memory", action="store_true", help="Also require process_info(Server, memory) on .NET")
args = parser.parse_args()
host, escript, checkout = [item.resolve(strict=True) for item in (args.dotnet, args.escript, args.checkout)]
erlc = escript.with_name("erlc" + escript.suffix)
otp = escript.parent.parent
if (otp / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
root = Path.cwd()
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="kernel-refc-", dir=root / "artifacts"))
fixtures = work / "original"
isolated = work / "strict-data"
fixtures.mkdir()
isolated.mkdir()
print("Local logs", work, flush=True)
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="2")
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
oracle_env = dict(env, ERL_FLAGS="+S 2:2", ERL_CRASH_DUMP=str(work / "oracle-crash.dump"))
suite = fixtures / "kernel_SUITE.erl"
suite.write_bytes(check(["git", "-C", checkout, "show", "OTP-29.2.1:lib/kernel/test/kernel_SUITE.erl"],
                        "upstream", env, root))
if digest(suite) != "cc96a216744a1d387115f34c5ae7d07ea900ca29c515aa9fd842d00abe4d9cd5":
    raise SystemExit("Unexpected kernel_SUITE source")
check([erlc, "-o", fixtures, suite], "erlc", oracle_env, fixtures)
validate(check([escript, source / "oracle.escript", fixtures], "oracle", oracle_env, fixtures), "oracle")
shutil.copyfile(fixtures / "oracle.etf", isolated / "oracle.etf")
original = root / "src/Otp/Original/Foundation"
for name, sha in {
    "kernel_refc": "9233a3a5b9d6de3dadc175beb0b60d732addb3a31fd717472e4cbe8e22daea3b",
    "gen": "da61198004c493a12f7f5cfeec60b696e71407300cb6d83544ff04d9413aacb2",
    "proc_lib": "d16cf269c1a728428b10a6eca58912f59249b6b939d825d724af34c0ae380131",
}.items():
    library = "kernel" if name == "kernel_refc" else "stdlib"
    folder = "Erlang.Otp.Kernel.Beam/Otp/ebin" if library == "kernel" else "Erlang.Otp.Stdlib.Beam/Otp"
    image = original / folder / (name + ".beam")
    installed, = (otp / "lib").glob(f"{library}-*/ebin/{name}.beam")
    if digest(image) != sha or digest(installed) != sha:
        raise SystemExit(f"Unexpected {name} BEAM")
    shutil.copyfile(image, fixtures / image.name)

for group, modes in (("stripped", ["strict"]), ("mixed", ["suite", "hybrid", "original"])):
    strict = group == "stripped"
    output = work / group
    build = [host, "build", source / "Probe.csproj", "-m:1", "-c", "Release",
             "--artifacts-path", output, "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
             f"-p:RepositoryRoot={root}"]
    if strict:
        removal = (source.parent / "managed/NoOriginal.targets").resolve(strict=True)
        build.append(f"-p:CustomAfterMicrosoftCommonTargets={removal}")
    else:
        build.append("-p:AllowBeam=true")
    check(build, "build-" + group, env, root)
    directory = output / "bin/Probe/release"
    for name in ("Erlang.Runtime.dll", "Erlang.Otp.Stdlib.dll", "Erlang.Otp.Kernel.dll"):
        print(group, name, digest(directory / name), flush=True)
    data = isolated if strict else fixtures
    for mode in modes:
        command = [host, directory / "Probe.dll", mode, data]
        if args.process_memory:
            command.append("--process-memory")
        validate(check(command, mode, dict(env, PATH=""), data), mode, not strict)
