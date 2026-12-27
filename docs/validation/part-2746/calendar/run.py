"""Paired calendar observations and all official calendar_SUITE test functions."""
from hashlib import sha256
from json import dumps
from os import environ
from pathlib import Path
from subprocess import check_output, run
from sys import argv
from tempfile import mkdtemp
from xml.sax.saxutils import escape

if len(argv) != 5:
    raise SystemExit("Usage: run.py RELEASE_DIRECTORY DOTNET_EXE OTP_INSTALLATION OTP_GIT")
release, dotnet, otp, source = [Path(arg).resolve() for arg in argv[1:]]
evidence = Path(__file__).resolve().parent
root = Path.cwd()
original = root / "src/Otp/Original/Foundation"
probe = root / "tests/Erlang.Tests/Resources/Beam"
escript = otp / "bin/escript.exe"
tag = "OTP-29.2.1"
commit = "6c3c93a67d57d665c2fe204fcf587cb22eaf328f"

def digest(path):
    return sha256(path.read_bytes()).hexdigest()

def git(*args):
    return check_output(["git", "-C", source, *args])

def checked(condition, message):
    if not condition:
        raise RuntimeError(message)

checked((otp / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1", "Wrong oracle")
checked(git("rev-parse", tag + "^{commit}").decode().strip() == commit, "Wrong OTP source")
checked(check_output([dotnet, "--version"]).decode().strip() == "10.0.400", "Wrong SDK")
for app, module, folder in [("stdlib", "calendar", "Erlang.Otp.Stdlib.Beam/Otp"),
                            ("kernel", "os", "Erlang.Otp.Kernel.Beam/Otp/ebin")]:
    image = original / folder / (module + ".beam")
    installed, = (otp / "lib").glob(f"{app}-*/ebin/{module}.beam")
    checked(digest(image) == digest(installed), f"Unexpected {module} image")
(root / "artifacts").mkdir(exist_ok=True)
work = Path(mkdtemp(prefix="calendar-", dir=root / "artifacts"))
print(work, flush=True)
env = dict(environ, DOTNET_PROCESSOR_COUNT="2", DOTNET_CLI_TELEMETRY_OPTOUT="1",
           DOTNET_ROOT=str(dotnet.parent), ERL_FLAGS="+S 2:2 +A 2")
env.pop("TZ", None)
def invoke(*args, cwd=root, zone=None, timeout=240):
    child = dict(env, TZ=zone) if zone else env
    run(args, check=True, env=child, cwd=cwd, timeout=timeout)

names = ["Runtime", "Runtime.Beam", "Terms", "Serialization", "Beam.Format"]
references = [release / f"Erlang.{name}.dll" for name in names]
inputs = references + [release / "Erlang.Otp.Stdlib.dll", release / "Erlang.Tests.deps.json"]
hashes = {p.name: digest(p) for p in inputs}
records = {"commit": commit, "inputs": hashes, "observations": {}}

def project(name):
    directory = work / name
    directory.mkdir()
    csproj = directory / (name + ".csproj")
    csproj.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="{escape(str(evidence / (name + ".cs")))}" />
    <Reference Include="{escape(";".join(map(str, references)))}" Private="false" />
  </ItemGroup>
</Project>
""", encoding="utf-8")
    invoke(dotnet, "build", csproj, "-c", "Release", "-m:1", "-p:NuGetAudit=false",
           "-p:UseSharedCompilation=false", cwd=directory)
    output = directory / "bin/Release/net10.0"
    return [dotnet, "exec", "--runtimeconfig", output / (name + ".runtimeconfig.json"),
            "--depsfile", release / "Erlang.Tests.deps.json", output / (name + ".dll"), original]

def compare(folder, files):
    for file in files:
        expected = folder / file
        for backend in ("Managed", "Beam"):
            actual = folder / (backend + "-" + file)
            checked(actual.read_bytes() == expected.read_bytes(), f"{folder.name}/{file}/{backend}")
        records["observations"][folder.name + "/" + file] = {
            "bytes": expected.stat().st_size,
            "otpManagedBeamSha256": digest(expected)
        }
    (work / "result.json").write_text(dumps(records, indent=2) + "\n", encoding="ascii")

pair = project("Pair")
berlin = "W. Europe Standard Time"
for label, zone in [("default", None), ("central", berlin), ("pacific", "Pacific Standard Time"),
                    ("stress", None)]:
    folder = work / label
    folder.mkdir()
    front = root / "tools/Validation/Erlang.OtpUpdateAudit/calendar-validation.escript"
    invoke(escript, evidence / "stress.escript" if label == "stress" else front, folder, zone=zone)
    for file in ["calendar_contract_probe.beam", "calendar_contract.etf"]:
        if file.endswith(".beam") or label != "stress":
            checked(digest(folder / file) == digest(probe / file), f"Changed fixture {file}")
    print(label, flush=True)
    invoke(*pair, folder, release, zone=zone)
    compare(folder, ["calendar_contract.etf", "calendar_local.etf"])

folder = work / "official"
folder.mkdir()
suite = project("Suite")
suite_source = folder / "calendar_SUITE.erl"
suite_source.write_bytes(git("show", tag + ":lib/stdlib/test/calendar_SUITE.erl"))
invoke(otp / "bin/erlc.exe", "+deterministic", suite_source.name, cwd=folder, zone=berlin)
invoke(escript, evidence / "suite.escript", cwd=folder, zone=berlin)
records["calendarSuiteSourceSha256"] = digest(suite_source)
records["calendarSuiteBeamSha256"] = digest(folder / "calendar_SUITE.beam")
invoke(*suite, folder, release, zone=berlin, timeout=3600)
compare(folder, ["suite.etf"])
checked(hashes == {p.name: digest(p) for p in inputs}, "Changed assembly inputs")
print("All ETF files match the fresh OTP observations and input hashes are unchanged.", flush=True)
