"""Build the probe against the supplied Release directory. Compare allowed local send prefixes."""
from pathlib import Path
from xml.sax.saxutils import escape
import subprocess
import sys
import tempfile

if len(sys.argv) not in (4, 6):
    raise SystemExit("run.py RELEASE_DIRECTORY DOTNET_SDK ESCRIPT [ROUNDS DEPTH]")
release, host, escript = (Path(arg).resolve() for arg in sys.argv[1:4])
source = Path(__file__).resolve().parent
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
pairs = [tuple(map(int, sys.argv[4:]))] if len(sys.argv) == 6 else [(60, 32), (300, 64), (12, 512), (30, 1)]
work = Path(tempfile.mkdtemp(prefix="sender-", dir="artifacts")).resolve()
print(work, flush=True)
project = work / "Sender.csproj"
references = ";".join(escape(str(release / f"Erlang.{name}.dll"))
                      for name in ["Runtime", "Terms", "Otp.*", "Serialization", "Beam.Format"])
project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="{escape(str(source / 'Program.cs'))}" />
    <Reference Include="{references}" />
  </ItemGroup>
</Project>
""", encoding="utf-8")
subprocess.run([host, "build", "-m:1", project, "-c", "Release", "-p:NuGetAudit=false"], check=True)
output = work / "bin/Release/net10.0"
managed = [host, "exec", "--runtimeconfig", output / "Sender.runtimeconfig.json",
           "--depsfile", release / "Erlang.Tests.deps.json", output / "Sender.dll"]

for rounds, depth in pairs:
    if not (3 <= rounds <= 1000 and 1 <= depth <= 512):
        raise SystemExit("Expected 3..1000 rounds and 1..512 messages")
    lower = rounds * depth + (rounds // 3) * (depth // 2)
    upper = (2 * rounds - (rounds + 2) // 3) * depth
    for label, command in [("OTP", [escript, source / "interrupted.escript"]), ("managed", managed)]:
        run = subprocess.run([*command, str(rounds), str(depth)], stdout=subprocess.PIPE,
                             stderr=subprocess.STDOUT, text=True, timeout=660)
        (work / f"{label}-{rounds}-{depth}.log").write_text(run.stdout, encoding="utf-8")
        print(label, run.stdout, flush=True)
        run.check_returncode()
        lines = run.stdout.splitlines()
        for mode, line in zip(("on_heap", "off_heap"), lines, strict=True):
            prefix, count = line.rsplit(" ", 1)
            if prefix != f"verified {mode} {rounds} {depth} {rounds * 3}" or not lower <= int(count) <= upper:
                raise SystemExit(f"Invalid {label} observation {line!r}")
