"""Compare unchanged lists_SUITE cases and local sequence controls across explicitly selected lists providers."""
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

SUITE = ("seq_loop", "seq_2", "seq_2_e", "seq_3", "seq_3_e", "otp_7230")
FIXTURE = ("up", "down", "step", "boundaries", "errors", "limit", "cancel")
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path)
parser.add_argument("oracle", type=Path)
parser.add_argument("otp_source", type=Path)
parser.add_argument("assemblies", type=Path)
parser.add_argument("--root", type=Path, default=Path.cwd())
parser.add_argument("--case", action="append", choices=SUITE+FIXTURE)
parser.add_argument("--backend", action="append", choices=("managed", "beam"))
parser.add_argument("--replay", type=Path)
args = parser.parse_args()
if not __debug__: raise SystemExit("Use Python without -O")
source = Path(__file__).resolve().parent
base = args.root.resolve(strict=True)
dotnet, oracle, otp, assemblies = (path.resolve(strict=True) for path in (args.dotnet, args.oracle, args.otp_source, args.assemblies))
assert (oracle / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1"
cases = args.case or SUITE[:5]
backends = args.backend or ["managed", "beam"]
assert len(set(cases)) == len(cases) and len(set(backends)) == len(backends)
(base / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="lists-suite-", dir=base / "artifacts"))
print("Logs", work, flush=True)
images, temp, output = work/"images", work/"tmp", work/"output"
for directory in (images, temp):
    directory.mkdir()
env = dict(os.environ, GIT_NO_LAZY_FETCH="1", GIT_OPTIONAL_LOCKS="0", DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="1",
           TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME", "ERL_COMPILER_OPTIONS"):
    env.pop(key, None)

def native(schedulers):
    return dict(env, ERL_FLAGS=f"+S {schedulers}:{schedulers} +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency",
                ERL_CRASH_DUMP=str(work/f"otp{schedulers}.dump"))

def invoke(argv, label, environment, seconds=45):
    try:
        result = subprocess.run(argv, cwd=work, env=environment, timeout=seconds, capture_output=True,
                                stdin=subprocess.DEVNULL)
    except subprocess.TimeoutExpired as error:
        (work/(label+".stdout")).write_bytes(error.stdout or b"")
        (work/(label+".stderr")).write_bytes(error.stderr or b"")
        raise
    (work/(label+".stdout")).write_bytes(result.stdout)
    (work/(label+".stderr")).write_bytes(result.stderr)
    result.check_returncode()
    return result.stdout.decode(errors="replace").splitlines()

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

pinned = "OTP-29.2.1:lib/stdlib/test/lists_SUITE.erl"
suite = images/"lists_SUITE.erl"
suite.write_bytes(subprocess.check_output(["git", "-C", otp, "show", pinned], env=env))
assert sha(suite) == "b365805a4a13cf5fa3218382902db53f4e78c7a10ea6f416492fa1424a603280"
shutil.copyfile(RESOURCES / "seq_probe.erl", images/"seq_probe.erl")
[lists] = (oracle/"lib").glob("stdlib-*/ebin/lists.beam")
shutil.copyfile(lists, images/lists.name)
suffix = ".exe" if os.name == "nt" else ""
erlc = oracle/"bin"/("erlc"+suffix)
erl = oracle/"bin"/("erl"+suffix)
invoke([erlc, "+deterministic", "-o", images, suite, images/"seq_probe.erl"], "erlc", native(1))
audit = ('lists:foreach(fun(M)->File=filename:join("images",atom_to_list(M)++".beam"),'
         '{ok,{M,[{imports,Imports}]}}=beam_lib:chunks(File,[imports]),'
         'io:format("~w ~w~n",[M,Imports]) end,[lists,lists_SUITE,seq_probe]),halt().')
invoke([erl, "-noshell", "-noinput", "-eval", audit], "imports", native(1))
folder = output/"bin/Probe/release"
program = source/"Program.cs"
project = stage(work, source)
digest = {path.name:sha(path) for path in images.glob("*.beam")}
if args.replay:
    old = args.replay.resolve(strict=True)
    prior = json.loads((old/"matrix.json").read_text())
    assert prior["program"] == sha(program) and prior["project"] == sha(project) and prior["images"] == digest
    assert prior["probe"] == sha(old/"output/bin/Probe/release/Probe.dll")
    shutil.copytree(old/"output/bin/Probe/release", folder)
    for dll in folder.glob("Erlang.*.dll"):
        shutil.copyfile(assemblies/dll.name, dll)
else:
    invoke([dotnet, "build", project, "-m:1", "-c", "Release", "--artifacts-path", output,
            "-p:UseSharedCompilation=false", "-p:BuildInParallel=false", "-p:NuGetAudit=false",
            f"-p:RuntimeAssemblies={assemblies}"], "build", env, 120)
runtime = {path.name:sha(path) for path in folder.glob("Erlang.*.dll")}
assert all(runtime[name] == sha(assemblies/name) for name in runtime)
assert {"Erlang.Runtime.dll", "Erlang.Runtime.Beam.dll", "Erlang.Otp.Stdlib.dll"}.issubset(runtime)
report = {"source":pinned, "sourceSha256":sha(suite), "fixture":sha(images/"seq_probe.erl"), "assemblies":runtime,
          "program":sha(program), "project":sha(project), "probe":sha(folder/"Probe.dll"),
          "images":digest, "imports":sha(work/"imports.stdout"), "cases":[]}
failed = []
for name in cases:
    subject = "lists_SUITE" if name in SUITE else "seq_probe"
    seconds = 180 if name == "otp_7230" else 45
    entry = {"case":name, "module":subject}
    expected = "[]" if name=="otp_7230" else "ok"
    run = f"R=lists_SUITE:{name}([]),{expected}=R," if subject=="lists_SUITE" else f"R=seq_probe:run({name}),ok=seq_probe:check(R),"
    for mode in ["otp1","otp2",*backends]:
        label = mode+"-"+name
        etf = work/(label+".etf")
        if mode.startswith("otp"):
            code = (f'spawn(fun() -> receive after {seconds*1000} -> halt(71) end end),'
                    + run + f'ok=file:write_file("{label}.etf",term_to_binary(R)),'
                    + f'io:format("~w~n",[R]),io:format("{name} ok~n"),halt().')
            config = native(int(mode[-1]))
            command = [erl, "-noshell", "-noinput", "-pa", images, "-eval", code]
        else:
            config = dict(env, PATH="")
            command = [dotnet, folder/"Probe.dll", mode, name, subject, images, str(seconds)]
        try:
            lines = invoke(command, label, config, seconds+10)
            assert etf.stat().st_size and lines.count(name+" ok") == 1
            entry[mode] = "ok"
        except (AssertionError, subprocess.CalledProcessError, subprocess.TimeoutExpired) as error:
            entry[mode+"Failure"] = str(error)
            failed.append(label)
        if etf.exists():
            entry[mode+"Sha256"] = sha(etf)
        print(label, "failed" if label in failed else "ok", flush=True)
    if entry.get("otp1Sha256") != entry.get("otp2Sha256"):
        failed.append("repeatability-"+name)
    report["cases"].append(entry)
    (work/"matrix.json").write_text(json.dumps(report, indent=2)+"\n", encoding="utf-8")
if failed:
    raise SystemExit("Failed "+", ".join(failed))
