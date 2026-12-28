"""Replay direct graph contracts and pinned stdlib suite cases through an existing Release build."""
from hashlib import sha256
import json
from os import environ
from pathlib import Path
import subprocess
from sys import argv
from tempfile import mkdtemp

if len(argv) != 5:
    raise SystemExit("Usage: run.py RELEASE SDK_DOTNET OTP_INSTALLATION OTP_SOURCE_GIT")
release, dotnet, otp, git = [Path(p).resolve(strict=True) for p in argv[1:]]
root = Path.cwd()
files = Path(__file__).resolve().parent
stdlib = root / "src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp"
tests = root / "tests/Erlang.Tests"
tools = root / "tools/Validation/Erlang.DigraphCompatibility"
if (otp / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
if subprocess.check_output([dotnet, "--version"]).decode().strip() != "10.0.400":
    raise SystemExit("Expected the .NET SDK 10.0.400")
commit = "6c3c93a67d57d665c2fe204fcf587cb22eaf328f"
if subprocess.check_output(["git", "-C", git, "rev-parse", "OTP-29.2.1^{commit}"]).decode().strip() != commit:
    raise SystemExit("Unexpected OTP source commit")
(root / "artifacts").mkdir(exist_ok=True)
work = Path(mkdtemp(prefix="graph-linked-", dir=root / "artifacts"))
print(work, flush=True)
environment = dict(environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="2",
                   DOTNET_CLI_TELEMETRY_OPTOUT="1", ERL_FLAGS="+S 2:2 +A 2")
for key in ("ERL_LIBS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    environment.pop(key, None)


def run(*args):
    subprocess.run(args, check=True, cwd=work, env=environment, timeout=300)


def git_show(name):
    return subprocess.check_output(["git", "-C", git, "show", f"{commit}:{name}"])


def digest(file):
    return sha256(file.read_bytes()).hexdigest()


def match(actual, reference):
    if actual.read_bytes() != reference.read_bytes():
        raise SystemExit(f"Difference in {actual.name}")
    return {"bytes": actual.stat().st_size, "sha256": digest(actual)}


inputs = ["Erlang.Runtime.dll", "Erlang.Runtime.Beam.dll", "Erlang.Otp.Stdlib.dll", "Erlang.Otp.Kernel.dll",
          "Erlang.Terms.dll", "Erlang.Serialization.dll", "Erlang.Beam.Format.dll", "Erlang.Runtime.Bundle.deps.json"]
record = {"commit": commit, "inputs": {path: digest(release / path) for path in inputs},
          "sources": {}, "images": {}, "fixtures": {}, "routes": {}}
sources = record["sources"]
for module in ("digraph", "digraph_utils"):
    name = module + ".erl"
    if git_show("lib/stdlib/src/" + name) != (stdlib / name).read_bytes():
        raise SystemExit(f"Different retained source for {name}")
    sources[name] = digest(stdlib / name)
    suite = module + "_SUITE.erl"
    (work / suite).write_bytes(git_show("lib/stdlib/test/" + suite))
    sources[suite] = digest(work / suite)
    run(otp / "bin/erlc.exe", "+deterministic", suite)
    record["images"][module + "_SUITE.beam"] = digest(work / (module + "_SUITE.beam"))
sources["erl_db_hash.c"] = sha256(git_show("erts/emulator/beam/erl_db_hash.c")).hexdigest()
for name in ("digraph.beam", "digraph_utils.beam", "io.beam"):
    reference, = otp.glob("lib/stdlib-*/ebin/" + name)
    record["images"][name] = match(stdlib / name, reference)["sha256"]

for command, name in [("capture", "digraph_contract"), ("ets-order", "ets_traversal_order")]:
    fixture = work / (name + ".etf")
    run(otp / "bin/escript.exe", tools / (command + ".escript"), fixture)
    record["fixtures"][fixture.name] = match(fixture, tests / "Resources/Beam" / fixture.name)
run(otp / "bin/escript.exe", files / "suite.escript")
suite = work / "suite.etf"
record["fixtures"][suite.name] = {"bytes": suite.stat().st_size, "sha256": digest(suite)}
run(dotnet, "build", files / "Suite.csproj", "-m:1", "-c", "Release",
    "--artifacts-path", work / "build", "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
    f"-p:ReleaseRoot={release}", f"-p:TestsRoot={tests}")
output = work / "build/bin/Suite/release"
for mode in ("Managed", "Beam", "ManagedGraph", "ManagedUtils"):
    run(dotnet, "exec", "--runtimeconfig", output / "Suite.runtimeconfig.json",
        "--depsfile", release / "Erlang.Runtime.Bundle.deps.json", output / "Suite.dll",
        stdlib, work, release, mode)
    record["routes"][mode] = {
        "contract": match(work / (mode + "-contract.etf"), work / "digraph_contract.etf"),
        "suite": match(work / (mode + "-suite.etf"), suite)
    }
for path in inputs:
    if record["inputs"][path] != digest(release / path):
        raise SystemExit(f"Release input changed during replay: {path}")
(work / "paired.json").write_text(json.dumps(record, indent=2) + "\n", encoding="ascii")
