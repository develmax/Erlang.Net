"""Exercise physical scheduler binding on Windows with the OTP 29.2.1 release."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

host, escript = (Path(x).resolve(strict=True) for x in sys.argv[1:])
source = Path(__file__).resolve().parent
root = Path.cwd()
if os.name != "nt" or (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected Windows and OTP 29.2.1")
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="binding-", dir=root / "artifacts"))
print("Logs", work, flush=True)
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="4")
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
oracle = dict(env, ERL_FLAGS="+S 4:4", ERL_CRASH_DUMP=str(work / "oracle.dump"))


def run(label, args, variables, cwd, expected=None):
    obs = subprocess.run(args, env=variables, cwd=cwd, capture_output=True, timeout=900)
    (work / (label + ".stdout")).write_bytes(obs.stdout)
    (work / (label + ".stderr")).write_bytes(obs.stderr)
    if obs.returncode or (expected and obs.stdout.decode().splitlines() != [expected]):
        print((obs.stdout + obs.stderr)[-1800:].decode(errors="replace"))
        raise RuntimeError(label)


for suffix in ("one", "two"):
    run("otp-" + suffix, [escript, source / "oracle.escript", work / (suffix + ".etf")], oracle, work)
reference = (work / "one.etf").read_bytes()
if (work / "two.etf").read_bytes() != reference:
    raise RuntimeError("The two independent OTP observations differ")
print("OTP", hashlib.sha256(reference).hexdigest(), flush=True)
for mode in ("strict", "beam"):
    data = work / (mode + "-input")
    data.mkdir()
    shutil.copyfile(work / "one.etf", data / "reference.etf")
    build = [host, "build", source / "Probe.csproj", "-m:1", "-c", "Release", "--artifacts-path",
             work / mode, "-p:UseSharedCompilation=false", "-p:NuGetAudit=false", f"-p:RepositoryRoot={root}"]
    if mode == "strict":
        removal = (source.parent / "managed/NoOriginal.targets").resolve(strict=True)
        build.append(f"-p:CustomAfterMicrosoftCommonTargets={removal}")
    else:
        erlc = escript.with_name("erlc" + escript.suffix)
        run("erlc", [erlc, "-o", data, source.parent / "cputopology/topology_protocol.erl"], oracle, data)
        build.append("-p:AllowBeam=true")
    run("build-" + mode, build, env, root)
    dll = work / mode / "bin/Probe/release/Probe.dll"
    for trial in ("one", "two"):
        run(mode + "-" + trial, [host, dll, mode, data], dict(env, PATH=""), data, f"ok {mode} rows=41 readings=156")
        report = (data / (mode + ".etf")).read_bytes()
        if report != reference:
            raise RuntimeError(mode + " encoded data")
        mask = data / (mode + ".tsv")
        if len(mask.read_text().splitlines()) != 156:
            raise RuntimeError(mode + " incomplete affinity observations")
        shutil.copyfile(mask, work / (mode + "-" + trial + ".tsv"))
        print("ok", mode, trial, "rows=41 readings=156", hashlib.sha256(report).hexdigest(), flush=True)
