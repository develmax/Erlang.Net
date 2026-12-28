"""Compare boxed integer ranges and actual process heap generations on the same spawned workers."""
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

profiles = json.loads(Path(__file__).with_name("inputs.json").read_text(encoding="utf-8"))
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path)
parser.add_argument("oracle", type=Path)
parser.add_argument("assemblies", type=Path)
parser.add_argument("--root", type=Path, default=Path.cwd())
parser.add_argument("--case", action="append")
parser.add_argument("--profile", choices=profiles, required=True)
parser.add_argument("--shared-host", type=Path)
parser.add_argument("--reserve", action="store_true", help="Set and verify a 17731-word minimum, then collect before each probe.")
parser.add_argument("--backend", action="append", choices=("managed", "beam"))
parser.add_argument("--replay", type=Path)
args = parser.parse_args()
if not __debug__: raise SystemExit("Use Python without -O")
source = Path(__file__).resolve().parent
base = args.root.resolve(strict=True)
dotnet, oracle, assemblies = (path.resolve(strict=True) for path in (args.dotnet, args.oracle, args.assemblies))
assert (oracle / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1"
entry = profiles[args.profile]
subject = entry["subject"]
cases = args.case or entry["cases"]
assert all(name in entry["cases"] for name in cases)
backends = args.backend or ["managed", "beam"]
assert len(set(cases)) == len(cases) and len(set(backends)) == len(backends)
(base / "artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="integer-", dir=base / "artifacts"))
print("Logs", work, flush=True)
images, temp, output = work/"images", work/"tmp", work/"output"
for directory in (images, temp):
    directory.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="1",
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

fixture = source / (subject + ".erl")
assert sha(fixture) == entry["sha256"]
shutil.copyfile(fixture,images/fixture.name)
[lists] = (oracle/"lib").glob("stdlib-*/ebin/lists.beam")
shutil.copyfile(lists, images/lists.name)
suffix = ".exe" if os.name == "nt" else ""
erlc = oracle/"bin"/("erlc"+suffix)
erl = oracle/"bin"/("erl"+suffix)
invoke([erlc, "+deterministic", "-o", images, images / fixture.name], "erlc", native(1))
audit = ('lists:foreach(fun(M)->File=filename:join("images",atom_to_list(M)++".beam"),'
         '{ok,{M,[{imports,Imports}]}}=beam_lib:chunks(File,[imports]),'
         'io:format("~w ~w~n",[M,Imports]) end,[lists,' + subject + ']),halt().')
invoke([erl, "-noshell", "-noinput", "-eval", audit], "imports", native(1))
folder = output/"bin/Probe/release"
program = source/"Program.cs"
project = stage(work, source)
digest = {path.name:sha(path) for path in images.glob("*.beam")}
if args.shared_host:
    assert not args.replay
    shared = args.shared_host.resolve(strict=True)
    prior = json.loads((shared / "matrix.json").read_text())
    assert shared.parent == work.parent and shared.name.startswith("integer-")
    assert "controller" not in prior and prior["program"] == sha(program) and prior["project"] == sha(project)
    folder = controller(shared, prior)
    assert prior["probe"] == sha(folder / "Probe.dll")
elif args.replay:
    old = args.replay.resolve(strict=True)
    prior = json.loads((old/"matrix.json").read_text())
    assert prior["program"] == sha(program) and prior["project"] == sha(project) and prior["images"] == digest
    assert prior["probe"] == sha(controller(old, prior) / "Probe.dll")
    shutil.copytree(controller(old, prior), folder)
    for dll in folder.glob("Erlang.*.dll"):
        shutil.copyfile(assemblies/dll.name, dll)
else:
    invoke([dotnet, "build", project, "-m:1", "-c", "Release", "--artifacts-path", output,
            "-p:UseSharedCompilation=false", "-p:BuildInParallel=false", "-p:NuGetAudit=false",
            f"-p:RuntimeAssemblies={assemblies}"], "build", env, 120)
runtime = {path.name:sha(path) for path in folder.glob("Erlang.*.dll")}
assert all(runtime[name] == sha(assemblies/name) for name in runtime)
assert {"Erlang.Runtime.dll", "Erlang.Runtime.Beam.dll", "Erlang.Otp.Stdlib.dll"}.issubset(runtime)
report = {"reserve":args.reserve, "fixture":sha(images / fixture.name), "assemblies":runtime,
          "program":sha(program), "project":sha(project), "probe":sha(folder/"Probe.dll"),
          "images":digest, "imports":sha(work/"imports.stdout"), "cases":[]}
if args.shared_host:
    report["controller"] = shared.name
failed = []
for name in cases:
    seconds = 45
    entry = {"case":name, "module":subject}
    run = f"R={subject}:run({name}),ok={subject}:check(R),"
    for mode in ["otp1","otp2",*backends]:
        label = mode+"-"+name
        etf = work/(label+".etf")
        if mode.startswith("otp"):
            code = (f'spawn(fun() -> receive after {seconds*1000} -> halt(71) end end),'
                    + ('process_flag(min_heap_size,17731),true=garbage_collect(),{heap_size,H}=process_info(self(),heap_size),true=(H>=17731),io:format("heap ~w~n",[H]),' if args.reserve else '')
                    + run + f'ok=file:write_file("{label}.etf",term_to_binary(R)),'
                    + f'io:format("~w~n",[R]),io:format("{name} ok~n"),halt().')
            config = native(int(mode[-1]))
            command = [erl, "-noshell", "-noinput", "-pa", images, "-eval", code]
        else:
            config = dict(env, PATH="")
            command = [dotnet, folder/"Probe.dll", mode, name, subject, images, str(seconds), "reserve" if args.reserve else "normal"]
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
