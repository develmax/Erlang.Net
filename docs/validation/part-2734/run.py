"""Run with the repository root as cwd, passing the Release Erlang.Tests output directory."""
from pathlib import Path
import subprocess
import sys
from xml.sax.saxutils import escape

scale = len(sys.argv) == 4 and sys.argv[3] == "--scale"
if len(sys.argv) != 4:
    raise SystemExit("Usage: run.py RELEASE_DIRECTORY DOTNET ESCRIPT_OR_--scale")

source = Path(__file__).resolve().parent
probe = "Scale.cs" if scale else "Copy.cs"
release = Path(sys.argv[1]).resolve()
work = Path("artifacts/generations-2734")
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
if scale:
    subprocess.run(command, check=True, timeout=60)
else:
    escript = Path(sys.argv[3]).resolve()
    if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
        raise SystemExit("Expected OTP 29.2.1")
    expected = subprocess.check_output([escript, source / "sharing.escript"], text=True, timeout=30).splitlines()
    actual = subprocess.check_output(command, text=True, timeout=60).splitlines()
    if len(expected) != 3 or len(actual) != 4 or actual[:3] != expected:
        raise SystemExit(f"OTP {expected}, managed {actual}")
    print(*actual, sep="\n")
