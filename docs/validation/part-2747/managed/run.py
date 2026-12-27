"""Build a resource-free runtime in an isolated output directory and compare with OTP."""
import hashlib
import os
from pathlib import Path
import subprocess
import sys
import tempfile


def command(argv, log, env):
    result = subprocess.run(argv, env=env, capture_output=True, timeout=600)
    (work / (log + ".stdout")).write_bytes(result.stdout)
    (work / (log + ".stderr")).write_bytes(result.stderr)
    if result.returncode:
        sys.stdout.buffer.write(result.stdout)
        sys.stderr.buffer.write(result.stderr)
        result.check_returncode()
    return result.stdout.splitlines()


if len(sys.argv) != 3:
    raise SystemExit("Run from the repository root: run.py SDK_DOTNET OTP_ESCRIPT")
host, escript = (Path(arg).resolve(strict=True) for arg in sys.argv[1:])
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
root = Path.cwd()
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="managed-only-", dir=root / "artifacts"))
print("Local logs", work, flush=True)
oracle = command([escript, source / "oracle.escript"], "oracle", os.environ.copy())
suffix = b" queue sort compare badarg empty gc scheduler_wall_time microstate_accounting mailbox"
if oracle != [b"ok public" + suffix, b"ok native" + suffix]:
    raise SystemExit(f"Unexpected oracle output: {oracle!r}")
environment = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="2")
command([
    host, "build", source / "Probe.csproj", "-m:1", "-c", "Release",
    "--artifacts-path", work, "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
    f"-p:RepositoryRoot={root}", f"-p:CustomAfterMicrosoftCommonTargets={source / 'NoOriginal.targets'}"
], "build", environment)
output = work / "bin/Probe/release"
for name in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    environment.pop(name, None)
environment["PATH"] = ""
actual = command([host, output / "Probe.dll"], "managed", environment)
if actual != oracle:
    raise SystemExit(f"OTP {oracle!r}, managed {actual!r}")
for name in ("Erlang.Runtime.dll", "Erlang.Otp.Stdlib.dll", "Erlang.Otp.Kernel.dll"):
    print(name, hashlib.sha256((output / name).read_bytes()).hexdigest())
print("OTP 29.2.1 and managed-only runs matched in both profiles")
print(*[line.decode() for line in actual], sep="\n")
