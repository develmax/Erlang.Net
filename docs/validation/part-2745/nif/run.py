"""Recompile a deterministic OTP fixture, then compare all three CLR execution paths."""
from hashlib import sha256
from pathlib import Path
from shutil import copyfile
from subprocess import run
from sys import argv
from tempfile import mkdtemp
from xml.sax.saxutils import escape

if len(argv) != 4:
    raise SystemExit("Usage: run.py RELEASE_DIRECTORY DOTNET_SDK ESCRIPT")

release, dotnet, escript = map(lambda p: Path(p).resolve(), argv[1:])
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")

source = Path(__file__).resolve().parent
fixtures = Path("tests/Erlang.Tests/Resources/Beam").resolve()
Path("artifacts").mkdir(exist_ok=True)
work = Path(mkdtemp(prefix="nif-errors-", dir="artifacts")).resolve()
print(work, flush=True)

def invoke(*args, timeout=120):
    run(args, check=True, cwd=work, timeout=timeout)

fixture = "nif_error_probe"
copyfile(fixtures / f"{fixture}.erl", work / f"{fixture}.erl")
invoke(escript.with_name("erlc.exe"), "+deterministic", f"{fixture}.erl")
if (work / f"{fixture}.beam").read_bytes() != (fixtures / f"{fixture}.beam").read_bytes():
    raise SystemExit("Current OTP output differs from the checked-in BEAM fixture")
invoke(escript, source / "oracle.escript")
expected = (work / "oracle.etf").read_bytes()
print(f"OTP {len(expected)} bytes, SHA-256 {sha256(expected).hexdigest()}", flush=True)

names = ["Runtime", "Runtime.Beam", "Runtime.Clr", "Terms", "Compiler",
         "Differential", "Serialization", "Beam.Format"]
assemblies = [release / f"Erlang.{name}.dll" for name in names]
inputs = {p: sha256(p.read_bytes()).hexdigest() for p in assemblies}
project = work / "Probe.csproj"
project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="{escape(str(source / "Probe.cs"))}" />
    <Reference Include="{escape(";".join(map(str, assemblies)))}" Private="false" />
  </ItemGroup>
</Project>
""", encoding="utf-8")
invoke(dotnet, "build", project, "-c", "Release", "-m:1", "-p:NuGetAudit=false",
       "-p:UseSharedCompilation=false")
output = work / "bin/Release/net10.0"
invoke(dotnet, "exec", "--runtimeconfig", output / "Probe.runtimeconfig.json",
       "--depsfile", release / "Erlang.Tests.deps.json", output / "Probe.dll", release)
for backend in ("AST", "generated", "BEAM"):
    if (work / f"{backend}.etf").read_bytes() != expected:
        raise SystemExit(f"{backend}: ETF mismatch")
for assembly, digest in inputs.items():
    if sha256(assembly.read_bytes()).hexdigest() != digest:
        raise SystemExit(f"Changed input {assembly}")
print("All three ETF files equal fresh OTP output. Referenced assembly hashes unchanged.")
