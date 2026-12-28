"""Build an isolated Release executable and compare the C# graph and ETS contracts."""
from hashlib import sha256
import json
from os import environ
from pathlib import Path
import subprocess
from sys import argv
from tempfile import mkdtemp

if len(argv) not in (4, 5):
    raise SystemExit("Usage: managed.py SDK_DOTNET OTP_ESCRIPT NO_ORIGINAL_TARGETS [SOURCE_ROOT]")
dotnet, escript, targets = [Path(p).resolve(strict=True) for p in argv[1:4]]
root = Path.cwd()
source = Path(argv[4]).resolve(strict=True) if len(argv) == 5 else root
files = Path(__file__).resolve().parent
tests = root / "tests/Erlang.Tests"
tools = root / "tools/Validation/Erlang.DigraphCompatibility"
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
if subprocess.check_output([dotnet, "--version"]).decode().strip() != "10.0.400":
    raise SystemExit("Expected the .NET SDK 10.0.400")
(root / "artifacts").mkdir(exist_ok=True)
work = Path(mkdtemp(prefix="graph-pure-", dir=root / "artifacts"))
print(work, flush=True)
environment = dict(environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="2",
                   DOTNET_CLI_TELEMETRY_OPTOUT="1")
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    environment.pop(key, None)


def digest(file):
    return sha256(file.read_bytes()).hexdigest()


record = {"targets": digest(targets), "fixtures": {}}
for command, name in [("capture", "digraph_contract"), ("ets-order", "ets_traversal_order")]:
    fixture = work / (name + ".etf")
    subprocess.run([escript, tools / (command + ".escript"), fixture],
                   check=True, env=environment, timeout=90)
    if fixture.read_bytes() != (tests / "Resources/Beam" / fixture.name).read_bytes():
        raise SystemExit(f"Changed OTP result for {fixture.name}")
    record["fixtures"][fixture.name] = {"bytes": fixture.stat().st_size, "sha256": digest(fixture)}

subprocess.run([dotnet, "build", files / "Pure.csproj", "-m:1", "-c", "Release",
                "--artifacts-path", work, "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
                f"-p:RepositoryRoot={source}", f"-p:TestsRoot={tests}",
                f"-p:CustomAfterMicrosoftCommonTargets={targets}"],
               check=True, env=environment, timeout=600)
output = work / "bin/Pure/release"
record["inputs"] = {file.name: digest(file) for file in sorted(output.glob("Erlang.*.dll"))}
expected = work / "digraph_contract.etf"
(output / "input.etf").write_bytes(expected.read_bytes())
environment["PATH"] = ""
subprocess.run([dotnet, output / "Pure.dll", "input.etf", "observed.etf"],
               check=True, cwd=output, env=environment, timeout=240)
actual = output / "observed.etf"
if actual.read_bytes() != expected.read_bytes():
    raise SystemExit("Managed graph result differs from OTP")
record["observed"] = {"bytes": actual.stat().st_size, "sha256": digest(actual)}
(work / "managed.json").write_text(json.dumps(record, indent=2) + "\n", encoding="ascii")
