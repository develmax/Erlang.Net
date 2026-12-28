"""Run with the repository root as cwd, passing the Release Erlang.Tests output directory."""
from pathlib import Path
import subprocess
import sys
from xml.sax.saxutils import escape

if len(sys.argv) != 6:
    raise SystemExit("Usage: run.py RELEASE_DIRECTORY DOTNET ROUNDS DEPTH ESCRIPT")
mode = sys.argv[3:5]
rounds, depth = map(int,mode)
if not (3 <= rounds <= 1000 and 1 <= depth <= 512):
    raise SystemExit("Expected 3..1000 rounds and 1..512 messages")
source = Path(__file__).resolve().parent
probe = "Transfer.cs"
release = Path(sys.argv[1]).resolve()
work = Path("artifacts/transfer-2743")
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
escript = Path(sys.argv[5]).resolve()
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")

expected = [f"verified {q} {rounds} {depth} {rounds*2}" for q in ("on_heap","off_heap")]

for label, invocation in [
    ("OTP",[escript,source / "transfer.escript",*mode]),
    ("managed",command + mode)
]:
    result = subprocess.run(invocation,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,
                            text=True,timeout=420)
    (work / (label+".log")).write_text(result.stdout,encoding="utf-8")
    print(label,result.stdout,flush=True)
    result.check_returncode()
    if result.stdout.splitlines() != expected:
        raise SystemExit(f"{label}: expected {expected}")
