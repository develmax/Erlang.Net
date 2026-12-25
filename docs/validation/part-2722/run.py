"""Run with the repository root as cwd, passing the Release Erlang.Tests output directory."""
from pathlib import Path
import re
import subprocess
import sys
from xml.sax.saxutils import escape

source = Path(__file__).resolve().parent
release = Path(sys.argv[1]).resolve()
work = Path("artifacts/proc-lib-counters")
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
    <Compile Include="{escape(str(source / 'Counters.cs'))}" />
    <Reference Include="{escape(str(release))}/Erlang.Runtime.dll;{escape(str(release))}/Erlang.Terms.dll;{escape(str(release))}/Erlang.Otp.*.dll;{escape(str(release))}/Erlang.Serialization.dll;{escape(str(release))}/Erlang.Beam.Format.dll" />
  </ItemGroup>
</Project>
""", encoding="utf-8")
host = sys.argv[2] if len(sys.argv) > 2 else "dotnet"
subprocess.run(["dotnet", "build", project.resolve(), "-c", "Release", "-p:NuGetAudit=false"], cwd=Path.cwd().parent, check=True)
output = work / "bin/Release/net10.0"
actual = subprocess.check_output([host, "exec", "--runtimeconfig", output / "ReportProbe.runtimeconfig.json",
                "--depsfile", release / "Erlang.Tests.deps.json", output / "ReportProbe.dll"], text=True)
escript = Path(sys.argv[3]).resolve()
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
for mode in ("send", "passive"):
    phases = subprocess.check_output([escript, source / "stages.escript", mode], text=True)
    (work / (mode + "-phases.txt")).write_text(phases)
    print(mode, phases)

def parse(text):
    rows = re.findall(r"^(\d+) \[\{(\d+),(\d+)\},\{(\d+),(\d+)\}\]$", text, re.M)
    if len(rows) != 5:
        raise SystemExit(text)
    return [tuple(map(int, row)) for row in rows]

observed = parse(actual)
for scenario in ("passive", "gc"):
    capture = subprocess.check_output([escript, source / (scenario + ".escript")], text=True)
    (work / (scenario + ".txt")).write_text(capture)
    print(scenario, "OTP and managed (minimum, inner reductions, heap, outer reductions, heap)")
    for reference, row in zip(parse(capture), observed, strict=True):
        print(reference, row)
        if reference[:3] != row[:3]:
            raise SystemExit("Unexpected inner snapshot")
        if reference[4] != row[4]:
            raise SystemExit("Unexpected outer heap size")
        if scenario == "passive" and reference[0] in (610, 987) and reference != row:
            raise SystemExit("Mismatch in large-heap passive control")
