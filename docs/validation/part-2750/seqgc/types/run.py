"""Cross-check the BEAM list-call proof against OTP's compiler modules."""
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from host import RESOURCES, controller, stage
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import tempfile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path)
parser.add_argument("oracle", type=Path)
parser.add_argument("assemblies", type=Path)
parser.add_argument("--core", type=Path)
parser.add_argument("--root", type=Path, default=Path.cwd())
args = parser.parse_args()
if not __debug__: raise SystemExit("Use Python without -O")
source = Path(__file__).resolve().parent
dotnet, oracle, assemblies = (x.resolve(strict=True) for x in (args.dotnet, args.oracle, args.assemblies))
assert (oracle / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1"
base = args.root.resolve(strict=True) / "artifacts"
base.mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(dir=base, prefix="listtypes-"))
print("Logs", work, flush=True)
out, temp = work/"output", work/"tmp"
temp.mkdir()
env = dict(os.environ, GIT_NO_LAZY_FETCH="1", GIT_OPTIONAL_LOCKS="0", DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="1",
           TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
for key in ("ERL_FLAGS", "ERL_LIBS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME", "ERL_COMPILER_OPTIONS"):
    env.pop(key, None)
native = dict(env, ERL_FLAGS="+S 1:1 +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency",
              ERL_CRASH_DUMP=str(work/"otp.dump"))
suffix = ".exe" if os.name == "nt" else ""

def invoke(argv, label, environment):
    result = subprocess.run(argv, cwd=work, env=environment, capture_output=True, timeout=90, stdin=subprocess.DEVNULL)
    (work/(label+".stdout")).write_bytes(result.stdout)
    (work/(label+".stderr")).write_bytes(result.stderr)
    result.check_returncode()
    return result.stdout.decode(errors="replace")

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

erl = source/"list_types_probe.erl"
invoke([oracle/"bin"/("erlc"+suffix), "+deterministic", "-o", work, erl], "erlc", native)
print(invoke([oracle/"bin"/("erl"+suffix), "-noshell", "-noinput", "-pa", work, "-eval",
              "list_types_probe:run(),halt()."], "otp", native).strip(), flush=True)
assert sha(work/"list-types.tsv") == "68c2df2d4045b57305d2ec1431ab415f362ccc8d05459aa75e14548cdfb053a3"
project = stage(work, source)
invoke([dotnet, "build", project, "-m:1", "-c", "Release", "--artifacts-path", out,
        "-p:UseSharedCompilation=false", "-p:BuildInParallel=false", "-p:NuGetAudit=false",
        f"-p:RuntimeAssemblies={assemblies}"], "build", env)
folder = out/"bin/Probe/release"
runtime = folder/"Erlang.Runtime.dll"
if args.core:
    shutil.copyfile(args.core.resolve(strict=True), runtime)
else:
    assert sha(runtime) == sha(assemblies/runtime.name)
print(invoke([dotnet, folder/"Probe.dll"], "check", dict(env, PATH="")), flush=True)
files = [erl, work/"list_types_probe.beam", source/"Program.cs", project,
         folder/"Probe.dll", runtime, work/"list-types.tsv", work/"projection.tsv"]
rows = (work/"projection.tsv").read_text().splitlines()
assert len(rows) == 8670 and all(row.split("\t")[0] == row.split("\t")[3] for row in rows)
assert sum(row.startswith("no\t") for row in rows) == 6083
(work/"evidence.json").write_text(json.dumps({f.name: sha(f) for f in files}, indent=2)+"\n")
