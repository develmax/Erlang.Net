"""Compare managed neighbour and nested exit reports with the Windows OTP 29.2.1 oracle."""
from pathlib import Path
import subprocess
import sys
import shutil
from xml.sax.saxutils import escape

sys.dont_write_bytecode = True
from peers import remote

if len(sys.argv) != 4:
    raise SystemExit("run.py RELEASE_DIRECTORY DOTNET ESCRIPT")
version = Path(sys.argv[3]).resolve().parent.parent / "releases/29/OTP_VERSION"
if version.read_text().strip() != "29.2.1":
    raise SystemExit("Requires OTP 29.2.1")
source = Path(__file__).resolve().parent
release = Path(sys.argv[1]).resolve()
work = Path("artifacts/proc-lib-neighbours") / release.parent.name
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
    <Compile Include="{escape(str(source / 'Neighbours.cs'))}" />
    <Reference Include="{escape(str(release))}/Erlang.Runtime.dll;{escape(str(release))}/Erlang.Terms.dll;{escape(str(release))}/Erlang.Otp.*.dll;{escape(str(release))}/Erlang.Serialization.dll;{escape(str(release))}/Erlang.Beam.Format.dll" />
  </ItemGroup>
</Project>
""", encoding="utf-8")
host = sys.argv[2] if len(sys.argv) > 2 else "dotnet"
subprocess.run(["dotnet", "build", project.resolve(), "-c", "Release", "-p:NuGetAudit=false"], cwd=Path.cwd().parent, check=True)
output = work / "bin/Release/net10.0"
shutil.copy2(release / "Erlang.Tests.dll", output)
actual = subprocess.check_output([host, "exec", "--runtimeconfig", output / "ReportProbe.runtimeconfig.json",
                "--depsfile", release / "Erlang.Tests.deps.json", output / "ReportProbe.dll"], text=True).splitlines()

expected = subprocess.check_output([sys.argv[3], source / "graph.escript"], text=True).splitlines()
nested = subprocess.check_output([sys.argv[3], source / "nested.escript"], text=True).splitlines()
for otp, managed in zip(nested, actual[-2:], strict=True):
    left, expected_cost = otp.rsplit(" ", 1)
    right, actual_cost = managed.rsplit(" ", 1)
    if left != right:
        raise SystemExit(f"Nested report mismatch: {left} / {right}")
    print(f"Nested stack {left.split()[-1]}, reductions OTP {expected_cost}, managed {actual_cost}")
actual = actual[:-2]
print(*actual, sep="\n")
distributed = remote(sys.argv[3])
if distributed != ["remote false 0", "remote true 1"] or actual != expected + distributed:
    raise SystemExit(f"Mismatch against OTP local graphs {expected} or distributed controls")
