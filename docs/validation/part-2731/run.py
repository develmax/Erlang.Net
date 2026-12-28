"""Run with the repository root as cwd, passing the Release Erlang.Tests output directory."""
from pathlib import Path
import subprocess
import sys
from xml.sax.saxutils import escape

if len(sys.argv) != 4:
    raise SystemExit("Usage: run.py RELEASE_DIRECTORY DOTNET ESCRIPT")

source = Path(__file__).resolve().parent
release = Path(sys.argv[1]).resolve()
work = Path("artifacts/spawn-2731")
work.mkdir(parents=True, exist_ok=True)
project = work / "SpawnProbe.csproj"
project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="{escape(str(source / 'Spawn.cs'))}" />
    <Reference Include="{escape(str(release))}/Erlang.Runtime.dll;{escape(str(release))}/Erlang.Runtime.Beam.dll;{escape(str(release))}/Erlang.Terms.dll;{escape(str(release))}/Erlang.Otp.*.dll;{escape(str(release))}/Erlang.Serialization.dll;{escape(str(release))}/Erlang.Beam.Format.dll" />
  </ItemGroup>
</Project>
""", encoding="utf-8")
host = sys.argv[2]
subprocess.run(["dotnet", "build", "-m:1", "-p:UseSharedCompilation=false", project.resolve(), "-c", "Release", "-p:NuGetAudit=false"], cwd=Path.cwd().parent, check=True)
output = work / "bin/Release/net10.0"
command = [host, "exec", "--runtimeconfig", output / "SpawnProbe.runtimeconfig.json",
                "--depsfile", release / "Erlang.Tests.deps.json", output / "SpawnProbe.dll"]
escript = Path(sys.argv[3]).resolve()
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
beam_source = work / "heap_need.erl"
beam_source.write_text("-module(heap_need).\n-export([build/1]).\nbuild(X) -> {" + ",".join(["X"]*300) + "}.\n")
subprocess.run([escript.with_name("erlc.exe"), "-o", work, beam_source], check=True)
expected = subprocess.check_output([escript, source / "spawn.escript"], text=True, timeout=30).splitlines()
actual = subprocess.check_output(command, text=True, timeout=90).splitlines()
if len(expected) != 39 or actual != expected:
    raise SystemExit(f"OTP {expected}, managed {actual}")
print(*actual, sep="\n")
