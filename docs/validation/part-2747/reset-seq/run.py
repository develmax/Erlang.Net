"""Compare sequential-trace reset with the pinned OTP runtime."""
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


def validate(output, label):
    expected = f"ok {label} reset=11 queues=2"
    if label != "strict":
        expected += " barriers=12 seq_trace_SUITE=print,send,recv,trace_exit"
    lines = output.decode("utf-8").splitlines()
    if not lines or lines[-1] != expected or (label != "oracle" and len(lines) != 1):
        raise AssertionError(lines)
    print(lines[-1], flush=True)


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path, help="Repository SDK host")
parser.add_argument("escript", type=Path, help="OTP 29.2.1 escript")
parser.add_argument("checkout", type=Path, help="Local Git repository containing OTP-29.2.1")
args = parser.parse_args()
host, escript, checkout = [item.resolve(strict=True) for item in (args.dotnet, args.escript, args.checkout)]
erlc = escript.with_name("erlc" + escript.suffix)
otp = escript.parent.parent
if (otp / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
root = Path.cwd()
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="reset-seq-", dir=root / "artifacts"))
fixtures = work / "original"
isolated = work / "strict-data"
fixtures.mkdir()
isolated.mkdir()
print("Local logs", work, flush=True)
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="2")
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
oracle_env = dict(env, ERL_FLAGS="+S 2:2", ERL_CRASH_DUMP=str(work / "oracle-crash.dump"))
inputs = [source / "reset_protocol.erl"]
for mod, sha in {
    "seq_trace_SUITE": "89cc504d03a3e3b0e744bbd9938e089a701030f98edea3375d4cdfd375a19f29",
}.items():
    path = fixtures / f"{mod}.erl"
    path.write_bytes(check(["git", "-C", checkout, "show", f"OTP-29.2.1:lib/kernel/test/{path.name}"],
                           f"source-{mod}", env, root))
    if digest(path) != sha:
        raise SystemExit(f"Unexpected {mod} source")
    inputs.append(path)
check([erlc, "-o", fixtures, *inputs], "erlc", oracle_env, fixtures)
validate(check([escript, source / "oracle.escript", fixtures], "oracle", oracle_env, fixtures), "oracle")
shutil.copyfile(fixtures / "oracle.etf", isolated / "oracle.etf")
original = root / "src/Otp/Original/Foundation"
for name, sha in {
    "net_kernel": "17dacc9ad0eaec67f9c1fb1d82c9b9b10c950ebd3f0bb4e5d6cc23b8af0136cd",
    "seq_trace": "cbd3fd886bbcc37602f2e83857ea8668ba2e5b05ede1aaeed39b8afaa6df17e2",
    "io": "3d6bb9fe8d202fd283376522a8f66e9d09d60d95f2a64235cb0fb4ab4b13fe23",
}.items():
    library = "kernel" if name in ("seq_trace", "net_kernel") else "stdlib"
    folder = "Erlang.Otp.Kernel.Beam/Otp/ebin" if library == "kernel" else "Erlang.Otp.Stdlib.Beam/Otp"
    image = original / folder / (name + ".beam")
    installed, = (otp / "lib").glob(f"{library}-*/ebin/{name}.beam")
    if digest(image) != sha or digest(installed) != sha:
        raise SystemExit(f"Unexpected {name} BEAM")
    shutil.copyfile(image, fixtures / image.name)

for mode in ("strict", "suite"):
    strict = mode == "strict"
    output = work / mode
    build = [host, "build", source / "Probe.csproj", "-m:1", "-c", "Release",
             "--artifacts-path", output, "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
             f"-p:RepositoryRoot={root}"]
    if strict:
        removal = (source.parent / "managed/NoOriginal.targets").resolve(strict=True)
        build.append(f"-p:CustomAfterMicrosoftCommonTargets={removal}")
    else:
        build.append("-p:AllowBeam=true")
    check(build, "build-" + mode, env, root)
    directory = output / "bin/Probe/release"
    print(mode, "Erlang.Runtime.dll", digest(directory / "Erlang.Runtime.dll"), flush=True)
    data = isolated if strict else fixtures
    # The upstream recv case deliberately uses a one-millisecond wait. Keep its body intact and
    # run the controlled before/between/after cases first, with no in-flight tier transitions.
    execution = dict(env, PATH="", DOTNET_TieredCompilation="0")
    validate(check([host, directory / "Probe.dll", mode, data], mode, execution, data), mode)
