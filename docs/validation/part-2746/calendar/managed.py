"""Exercise every managed calendar export with the BEAM engine and pinned helpers absent."""
from hashlib import sha256
import json
from os import environ
from pathlib import Path
import subprocess
from sys import argv
from tempfile import mkdtemp

if len(argv) not in (4, 5):
    raise SystemExit("Usage: managed.py SDK_DOTNET OTP_ESCRIPT NO_ORIGINAL_TARGETS [SOURCE_ROOT]")
dotnet, escript, targets = [Path(p).resolve(strict=True) for p in argv[1:4]]
root = Path.cwd()
source = Path(argv[4]).resolve(strict=True) if len(argv) == 5 else root
files = Path(__file__).resolve().parent
if (escript.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise SystemExit("Expected OTP 29.2.1")
if subprocess.check_output([dotnet, "--version"]).decode().strip() != "10.0.400":
    raise SystemExit("Expected the .NET SDK 10.0.400")
(root / "artifacts").mkdir(exist_ok=True)
work = Path(mkdtemp(prefix="calendar-pure-", dir=root / "artifacts"))
print(work, flush=True)
environment = dict(environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="2",
                   DOTNET_CLI_TELEMETRY_OPTOUT="1")
environment.pop("TZ", None)
subprocess.run([dotnet, "build", files / "CalendarManaged.csproj", "-m:1", "-c", "Release",
                "--artifacts-path", work, "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
                f"-p:RepositoryRoot={source}", f"-p:CustomAfterMicrosoftCommonTargets={targets}"],
               check=True, env=environment, timeout=600)
output = work / "bin/CalendarManaged/release"
def digest(file):
    return sha256(file.read_bytes()).hexdigest()

record = {"inputs": {file.name: digest(file) for file in output.glob("Erlang.*.dll")},
          "targets": digest(targets), "profiles": {}}
for label, zone in [("default", None), ("central", "W. Europe Standard Time"),
                    ("pacific", "Pacific Standard Time")]:
    env = dict(environment, TZ=zone) if zone else dict(environment)
    observations = work / label
    observations.mkdir()
    print(label, flush=True)
    subprocess.run([escript, root / "tools/Validation/Erlang.OtpUpdateAudit/calendar-validation.escript",
                    observations], check=True, env=env, timeout=120)
    expected = observations / "direct.etf"
    subprocess.run([escript, files / "direct.escript", observations, expected],
                   check=True, env=env, timeout=120)
    for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
        env.pop(key, None)
    env["PATH"] = ""
    # Only the ETF crosses into this directory. No OTP executable or BEAM path is passed.
    (output / "input.etf").write_bytes(expected.read_bytes())
    subprocess.run([dotnet, output / "CalendarManaged.dll", "input.etf", "observed.etf"],
                   check=True, cwd=output, env=env, timeout=240)
    actual = output / "observed.etf"
    if actual.read_bytes() != expected.read_bytes():
        raise SystemExit(f"Different direct observations for {label}")
    record["profiles"][label] = {"bytes": actual.stat().st_size, "sha256": digest(actual)}
    (work / "managed.json").write_text(json.dumps(record, indent=2) + "\n", encoding="ascii")
