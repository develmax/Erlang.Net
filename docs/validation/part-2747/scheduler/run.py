"""Check the OTP 29.2.1 runtime_tools scheduler on both selected backends."""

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
parser.add_argument("--source", type=Path, required=True, help="Git repository containing OTP-29.2.1")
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
work = Path(tempfile.mkdtemp(prefix="scheduler-library-", dir=root / "artifacts"))
print("Logs", work, flush=True)
fixtures, isolated = work / "fixtures", work / "isolated"
fixtures.mkdir()
isolated.mkdir()
temp = work / "tmp"
temp.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT=str(args.build_workers),
           TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
def flags(normal):
    return dict(env, ERL_FLAGS=f"+S {normal}:{normal} +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency",
                ERL_CRASH_DUMP=str(work / "oracle.dump"))


tag = "OTP-29.2.1"
repository = args.source.resolve(strict=True)


def git(*args):
    return subprocess.check_output(["git", "-C", repository, *args], env=env, timeout=60)


assert git("rev-parse", tag + "^{commit}").strip() == b"6c3c93a67d57d665c2fe204fcf587cb22eaf328f"
suite = fixtures / "scheduler_SUITE.erl"
suite.write_bytes(git("show", tag + ":lib/runtime_tools/test/scheduler_SUITE.erl"))
assert digest(suite) == "abbfd8dd4d586224e123fc5e56f038b23f0bacb8a2d6e90ba583e8b83f8277cd"
images = root / "src/Otp/Original"
runtime_tools = images / "Development/Erlang.Otp.RuntimeTools.Beam/Otp"
assert (runtime_tools / "src/scheduler.erl").read_bytes() == git("show", tag + ":lib/runtime_tools/src/scheduler.erl")
for image, app in ((runtime_tools / "ebin/scheduler.beam", "runtime_tools-2.5.1"),
                   (images / "Foundation/Erlang.Otp.Stdlib.Beam/Otp/lists.beam", "stdlib-8.1.3")):
    installed = escript.parent.parent / "lib" / app / "ebin" / image.name
    assert image.read_bytes() == installed.read_bytes(), (image, installed)
    shutil.copyfile(image, fixtures / image.name)
run([erlc, "-o", fixtures, suite], "erlc", flags(1), fixtures)
for normal in (1, 2):
    destination = fixtures / f"n{normal}.etf"
    lines = run([escript, source / "oracle.escript", fixtures, destination], f"otp-n{normal}", flags(normal), fixtures)
    assert lines[-1] == "ok otp exports=6 vectors=79 errors=34 suite=3", lines[-1]
    print(lines[-1], flush=True)
configuration = "Debug" if args.debug else "Release"
matrix = []
for build_type in ("strict", "mixed"):
    strict = build_type == "strict"
    target = work / build_type
    build = [host, "build", source / "Probe.csproj", "-m:1", "-c", configuration,
             "--artifacts-path", target, "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
             f"-p:RepositoryRoot={root}"]
    if strict:
        removal = (source.parent / "managed/NoOriginal.targets").resolve(strict=True)
        build.append(f"-p:CustomAfterMicrosoftCommonTargets={removal}")
    else:
        build.append("-p:AllowBeam=true")
    run(build, "build-" + build_type, env, root)
    folder = target / "bin/Probe" / configuration.lower()
    assemblies = {f.name: digest(f) for f in folder.glob("Erlang.*.dll")}
    assert "Erlang.Otp.Stdlib.dll" in assemblies
    assert ("Erlang.Runtime.Beam.dll" in assemblies) != strict
    print(build_type, "scheduler provider", assemblies["Erlang.Otp.Stdlib.dll"], flush=True)
    for mode in (("strict",) if strict else ("suite", "lists", "original", "original_lists")):
        for normal in (1, 2):
            label = mode + f"-n{normal}"
            data = (isolated if strict else work) / label
            data.mkdir()
            reference = fixtures / f"n{normal}.etf"
            shutil.copyfile(reference, data / "oracle.etf")
            if not strict:
                for beam in fixtures.glob("*.beam"):
                    shutil.copyfile(beam, data / beam.name)
            actual = data / (mode + ".etf")
            result = run([host, folder / "Probe.dll", mode, data], label,
                         dict(env, PATH="", DOTNET_PROCESSOR_COUNT=str(normal)), data,
                         f"ok {mode} exports=6 vectors=79 errors=34 suite={0 if strict else 3} reports={0 if strict else 12}")
            proof = run([escript, source / "verify.escript", reference, actual, label],
                        "verify-" + label, flags(normal), fixtures, f"ok {label} exact=79")
            resources = json.loads((data / "resources.json").read_text(encoding="utf-8"))
            assert resources["iterations"] == 32 and resources["clrBytes"] > 0
            matrix.append(dict(configuration=configuration, assemblies=assemblies, lane=mode, workers=normal,
                               resources=resources,
                               application="runtime_tools", scheduler="Beam" if mode.startswith("original") else "Managed",
                               lists="Beam" if mode.endswith("lists") else "Managed",
                               beams={f.name: digest(f) for f in data.glob("*.beam")},
                               suiteSource=digest(suite), oracleEtf=digest(reference), actualEtf=digest(actual),
                               result=result[0], proof=proof[0]))
            (work / "matrix.json").write_text(json.dumps(matrix, indent=2) + "\n", encoding="utf-8")
assert len(matrix) == 10
