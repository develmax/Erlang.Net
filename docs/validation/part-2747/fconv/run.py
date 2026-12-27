"""Check the OTP 29.2.1 BEAM fconv instruction against signed integer and float inputs."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile


def run(argv, label, env, cwd, expected=None):
    result = subprocess.run(argv, env=env, cwd=cwd, timeout=900, capture_output=True)
    (work / (label + ".stdout")).write_bytes(result.stdout)
    (work / (label + ".stderr")).write_bytes(result.stderr)
    lines = result.stdout.decode(errors="replace").splitlines()
    if result.returncode or (expected is not None and lines != [expected]):
        print(result.stdout[-1800:].decode(errors="replace"), result.stderr[-1800:].decode(errors="replace"))
        result.check_returncode()
        raise AssertionError((label, expected, lines))
    if expected is not None:
        print(expected, flush=True)
    return lines


def digest(file):
    return hashlib.sha256(file.read_bytes()).hexdigest()


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path)
parser.add_argument("escript", type=Path)
parser.add_argument("--debug", action="store_true")
parser.add_argument("--build-workers", type=int, choices=(1, 2), default=2)
args = parser.parse_args()
host, escript = (arg.resolve(strict=True) for arg in (args.dotnet, args.escript))
erlc = escript.with_name("erlc" + escript.suffix)
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
if not __debug__:
    raise SystemExit("Use Python without -O")
root = Path.cwd()
source = Path(__file__).resolve().parent
(root / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="beam-fconv-", dir=root / "artifacts"))
print("Logs", work, flush=True)
fixtures = work / "fixtures"
fixtures.mkdir()
temp = work / "tmp"
temp.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT=str(args.build_workers),
           TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
def flags(normal):
    return dict(env, ERL_FLAGS=f"+S {normal}:{normal} +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency",
                ERL_CRASH_DUMP=str(work / "oracle.dump"))


run([erlc, "-o", fixtures, source / "float_conversion.erl"], "erlc", flags(1), fixtures)
reference = fixtures / "oracle.etf"
run([escript, source / "oracle.escript", fixtures, reference], "otp", flags(1), fixtures,
    "ok otp single=543 pair=22 errors=32")
configuration = "Debug" if args.debug else "Release"
output = work / "build"
run([host, "build", source / "Probe.csproj", "-m:1", "-c", configuration,
     "--artifacts-path", output, "-p:UseSharedCompilation=false", "-p:NuGetAudit=false", "-p:AllowBeam=true",
     f"-p:RepositoryRoot={root}"], "build", env, root)
folder = output / "bin/Probe" / configuration.lower()
assemblies = {file.name: digest(file) for file in folder.glob("Erlang.*.dll")}
assert "Erlang.Runtime.Beam.dll" in assemblies
matrix = []
for normal in (1, 2):
    name = f"n{normal}"
    actual = fixtures / (name + ".etf")
    result = run([host, folder / "Probe.dll", name, fixtures], name,
                 dict(env, PATH="", DOTNET_PROCESSOR_COUNT=str(normal)), fixtures,
                 f"ok {name} exact=565 errors=32")
    proof = run([escript, source / "verify.escript", reference, actual, name],
                "verify-" + name, flags(normal), fixtures, f"ok {name} exact=565")
    matrix.append(dict(configuration=configuration, assemblies=assemblies, workers=normal,
                       callerBeam=digest(fixtures / "float_conversion.beam"),
                       oracleEtf=digest(reference), actualEtf=digest(actual), result=result[0], proof=proof[0]))
    (work / "matrix.json").write_text(json.dumps(matrix, indent=2) + "\n", encoding="utf-8")
assert len(matrix) == 2
