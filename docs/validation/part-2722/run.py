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
command = [host, "exec", "--runtimeconfig", output / "ReportProbe.runtimeconfig.json",
                "--depsfile", release / "Erlang.Tests.deps.json", output / "ReportProbe.dll"]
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

for scenario in ("passive", "gc"):
    options = ["send"] if scenario == "gc" else []
    if "--heap" in sys.argv[4:]:
        options.append("--heap")
    actual = subprocess.check_output(command + options, text=True)
    for line in actual.splitlines():
        if line.startswith("heap "):
            print(scenario, line)
    observed = parse(actual)
    if scenario == "gc":
        expected = subprocess.check_output([escript, source / "send.escript"], text=True).splitlines()
        copies = [line[5:] for line in actual.splitlines() if line.startswith("copy ")]
        if not expected or copies != expected:
            raise SystemExit(f"Send costs differ. OTP {expected}, managed {copies}")
        print("Send costs matched", len(copies), "lengths for both ! and send/2")
    capture = subprocess.check_output([escript, source / (scenario + ".escript")], text=True)
    (work / (scenario + ".txt")).write_text(capture)
    print(scenario, "OTP and managed (minimum, inner reductions, heap, outer reductions, heap)")
    traces = [line for line in capture.splitlines() if line.startswith("[")]
    references = parse(capture)
    for reference, row, trace in zip(references, observed, traces, strict=True):
        print(reference, row, flush=True)
        if reference[:3] != row[:3]:
            raise SystemExit("Unexpected inner snapshot")
        if reference[4] != row[4]:
            raise SystemExit("Unexpected outer heap size")
        # Allow only the documented residual at the two-collection boundary.
        excess = row[3] - reference[3]
        tolerance = (1 if scenario == "gc" else 2) if reference[0] == 233 else 0
        if not 0 <= excess <= tolerance:
            raise SystemExit("Unexpected outer reductions")

        if reference[2] != reference[4]:
            # Diagnostic for this increasing-size matrix only. Stop at the
            # observed outer class. Later GC belongs to the second report.
            moves = []
            for young, capacity, old, reclaimed in re.findall(
                r"gc_(?:major|minor)_end,\[(\d+),(\d+),(\d+),\d+,undefined,(\d+)\]", trace
            ):
                if int(reclaimed):
                    moves.append(int(young) + int(old))
                if int(capacity) == reference[4]:
                    break
            if not moves or int(capacity) != reference[4]:
                raise SystemExit("Incomplete OTP growth trace")
            # Subtract the large-heap interval to cancel the cold entry cost.
            otp_extra = reference[3] - reference[1] - (references[-1][3] - references[-1][1])
            managed_extra = row[3] - row[1] - (observed[-1][3] - observed[-1][1])
            print("Growth live words", moves, "extra reductions OTP", otp_extra, "managed", managed_extra)
            if otp_extra != sum(max(1, words // 10) for words in moves):
                raise SystemExit("Unexplained OTP growth cost")
