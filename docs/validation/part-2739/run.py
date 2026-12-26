"""Run with the repository root as cwd, passing the Release Erlang.Tests output directory."""
from pathlib import Path
import subprocess
import sys
from xml.sax.saxutils import escape

mode = sys.argv[3:] or ["scratch"]
if len(sys.argv) < 3 or mode not in (["scratch"], ["steady"], ["reverse"]):
    raise SystemExit("Usage: run.py RELEASE_DIRECTORY DOTNET [scratch|steady|reverse]")

source = Path(__file__).resolve().parent
probe = "Scratch.cs" if mode == ["scratch"] else "Steady.cs"
release = Path(sys.argv[1]).resolve()
work = Path(f"artifacts/{mode[0]}-2739")
work.mkdir(parents=True, exist_ok=True)
project = work / "ReportProbe.csproj"
project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="{escape(str(source / probe))}" />
    <Reference Include="{escape(str(release))}/Erlang.Runtime.dll;{escape(str(release))}/Erlang.Terms.dll;{escape(str(release))}/Erlang.Otp.*.dll;{escape(str(release))}/Erlang.Serialization.dll;{escape(str(release))}/Erlang.Beam.Format.dll" />
  </ItemGroup>
</Project>
""", encoding="utf-8")
host = sys.argv[2]
subprocess.run(["dotnet", "build", "-m:1", "-p:UseSharedCompilation=false", project.resolve(), "-c", "Release", "-p:NuGetAudit=false"], cwd=Path.cwd().parent, check=True)
output = work / "bin/Release/net10.0"
command = [host, "exec", "--runtimeconfig", output / "ReportProbe.runtimeconfig.json",
                "--depsfile", release / "Erlang.Tests.deps.json", output / "ReportProbe.dll"]
subprocess.run(command + mode, check=True, timeout=60)
