"""Replay gen and proc_lib backend contracts. Run from the repository root."""
from hashlib import sha256
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile


def check(command, name, env=None):
    result = subprocess.run(command, capture_output=True, timeout=600, env=env)
    (work / (name + ".stdout")).write_bytes(result.stdout)
    (work / (name + ".stderr")).write_bytes(result.stderr)
    if result.returncode:
        sys.stdout.buffer.write(result.stdout)
        sys.stderr.buffer.write(result.stderr)
        result.check_returncode()
    return result.stdout


if len(sys.argv) != 4:
    raise SystemExit("run.py DOTNET_SDK ESCRIPT OTP_GIT_CHECKOUT")
host, escript, reference = (Path(arg).resolve(strict=True) for arg in sys.argv[1:])
root = Path.cwd()
source = Path(__file__).resolve().parent
oracle = escript.parent.parent
if (oracle / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="gen-", dir=root / "artifacts"))
print("Local logs", work, flush=True)
original = root / "src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp"
installed, = (oracle / "lib").glob("stdlib-*/ebin")
for name, digest in [
        ("gen.beam", "da61198004c493a12f7f5cfeec60b696e71407300cb6d83544ff04d9413aacb2"),
        ("proc_lib.beam", "d16cf269c1a728428b10a6eca58912f59249b6b939d825d724af34c0ae380131")]:
    for folder in (installed, original):
        if sha256((folder / name).read_bytes()).hexdigest() != digest:
            raise SystemExit(f"Unexpected {folder / name}")
tag = "OTP-29.2.1"
if check(["git", "-C", reference, "rev-parse", tag + "^{commit}"], "tag").strip() != b"6c3c93a67d57d665c2fe204fcf587cb22eaf328f":
    raise SystemExit("Expected the pinned commit")
suite = work / "gen_server_SUITE.erl"
suite.write_bytes(check(["git", "-C", reference, "show", tag + ":lib/stdlib/test/gen_server_SUITE.erl"], "suite"))
if sha256(suite.read_bytes()).hexdigest() != "6d785b7d93ef0f496d29e44a051ce44e15f303d2bbbeec948e141367cd387f6a":
    raise SystemExit("Unexpected upstream suite source")
check([escript.with_name("erlc.exe"), "-W0", "-o", work, suite], "compile")
for observer in ["gen_sys_observer391", "gen_sys_server391", "gen_status_callback391", "gen_status_legacy391"]:
    shutil.copyfile(root / "tests/Erlang.Tests/Resources/LibraryProcesses391" / (observer + ".beam"),
                    work / (observer + ".beam"))
rows = work / "rows.etf"
print(check([escript, source / "oracle.escript", rows], "oracle").decode().strip(), flush=True)
check([escript, source / "effects.escript", work], "effects")
for file in (rows, work / "observer.etf"):
    print(file.name, sha256(file.read_bytes()).hexdigest(), flush=True)
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="2")
clean = {k: v for k, v in env.items() if not k.upper().startswith(("ERL_", "ERLANG_"))}
clean["PATH"] = ""
for profile in ("strict", "mixed"):
    out = work / profile
    flags = [f"-p:CustomAfterMicrosoftCommonTargets={source.parent / 'managed/NoOriginal.targets'}"] \
        if profile == "strict" else ["-p:IncludeBeam=true"]
    check([host, "build", source / "GenProbe.csproj", "-m:1", "-c", "Release", "--artifacts-path", out,
           "-p:UseSharedCompilation=false", "-p:NuGetAudit=false", f"-p:RepositoryRoot={root}", *flags],
          "build-" + profile, env)
    probe = out / "bin/GenProbe/release/GenProbe.dll"
    for kind, parameters, total in ([("strict", [], 70)] if profile == "strict" else
                                    [("managed", ["managed", work], 431), ("beam", [original, work], 431)]):
        result = check([host, probe, rows, *parameters], kind, clean).decode().splitlines()
        backend = "BEAM" if kind == "beam" else "managed"
        print(kind, *result, sep="\n", flush=True)
        if result != [f"gen {backend} exports 30", f"proc_lib {backend} exports 39", f"matched {total}/{total}"]:
            raise SystemExit(f"Unexpected {kind} result")
