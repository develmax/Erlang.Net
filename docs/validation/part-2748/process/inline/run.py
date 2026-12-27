"""Bounded independent hibernate/0 comparison on pinned OTP and the mixed .NET runtime."""
from pathlib import Path
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import tempfile

cases = ("queued", "minimal", "tail", "last", "dynamic", "deep", "data", "both", "reload_tail", "reload_last")
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet", type=Path)
parser.add_argument("oracle", type=Path)
parser.add_argument("assemblies", type=Path)
parser.add_argument("--root", type=Path, default=Path.cwd())
parser.add_argument("--case", choices=cases, action="append")
parser.add_argument("--replay", type=Path, help="Reuse the compiled probe from a previous run and replace the selected runtime assemblies in a private copy.")
args = parser.parse_args()
if not __debug__: raise SystemExit("Use Python without -O")
source = Path(__file__).resolve().parent
dotnet, otp, assemblies, base = (item.resolve(strict=True) for item in (args.dotnet, args.oracle, args.assemblies, args.root))
assert (otp/"releases/29/OTP_VERSION").read_text().strip() == "29.2.1"
selected = args.case or cases
assert len(set(selected)) == len(selected)
(base/"artifacts").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="inline-", dir=base/"artifacts"))
print("Logs", work, flush=True)
images, temp, output = work/"images", work/"tmp", work/"output"
for directory in (images, temp): directory.mkdir()
env = dict(os.environ, DOTNET_ROOT=str(dotnet.parent), DOTNET_PROCESSOR_COUNT="1",
           TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME"):
    env.pop(key, None)
suffix = ".exe" if os.name == "nt" else ""

def oracle(schedulers):
    return dict(env, ERL_FLAGS=f"+S {schedulers}:{schedulers} +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency",
                ERL_CRASH_DUMP=str(work/f"otp{schedulers}.dump"))

def invoke(label, argv, config, seconds=45):
    try:
        result = subprocess.run(argv, cwd=work, env=config, capture_output=True, timeout=seconds)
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

probe = source/"in_place_probe.erl"
image = images/"in_place_probe.beam"
invoke("erlc", [otp/"bin"/("erlc"+suffix), "+deterministic", "-o", images, probe], oracle(1))
disassemble = ('{beam_file,in_place_probe,_,_,_,Fs}=beam_disasm:file("images/in_place_probe.beam"),'
               'io:format("~w~n",[Fs]),halt().')
invoke("disasm", [otp/"bin"/("erl"+suffix), "-noshell", "-noinput", "-eval", disassemble], oracle(1))
program = source/"Program.cs"
folder = output/"bin/Probe/release"
if args.replay:
    old = args.replay.resolve(strict=True)
    prior = json.loads((old/"matrix.json").read_text())
    assert prior["program"] == sha(program) and prior["image"] == sha(image)
    assert prior["probe"] == sha(old/"output/bin/Probe/release/Probe.dll")
    shutil.copytree(old/"output/bin/Probe/release", folder)
    for dll in folder.glob("Erlang.*.dll"): shutil.copyfile(assemblies/dll.name, dll)
else:
    invoke("build", [dotnet,"build",source/"Probe.csproj","-m:1","-c","Release","--artifacts-path",output,
                     "-p:UseSharedCompilation=false","-p:BuildInParallel=false","-p:NuGetAudit=false",
                     f"-p:RuntimeAssemblies={assemblies}"], env, 120)
runtime = {path.name:sha(path) for path in folder.glob("Erlang.*.dll")}
assert all(runtime[name] == sha(assemblies/name) for name in runtime)
assert {"Erlang.Runtime.dll", "Erlang.Runtime.Beam.dll", "Erlang.Otp.Stdlib.dll"}.issubset(runtime)
report = {"program":sha(program),"probe":sha(folder/"Probe.dll"),"source":sha(probe),"image":sha(image),"runtime":runtime,"cases":[]}
failures = []
for name in selected:
    entry = {"name":name}
    for mode in ("otp1","otp2","mixed"):
        label = f"{mode}-{name}"
        etf = work/(label+".etf")
        if mode.startswith("otp"):
            code = ('spawn(fun() -> receive after 30000 -> halt(71) end end),'
                    f'R=in_place_probe:run({name}),ok=file:write_file("{label}.etf",term_to_binary(R)),'
                    f'io:format("~w~n",[R]),ok=in_place_probe:check(R),io:format("{name} ok~n"),halt().')
            if name.startswith("reload_"):
                call="tail,[]" if name=="reload_tail" else "direct,[self(),tok]"
                code = ('spawn(fun() -> receive after 30000 -> halt(71) end end),M=in_place_probe,'
                        '{M,B,F}=code:get_object_code(M),{module,M}=code:load_binary(M,F,B),'
                        f'{{P,T}}=spawn_monitor(M,{call}),'
                        'Wait=fun W(0)->error(blocked); W(N)->case process_info(P,status) of '
                        '{status,waiting}->ok;_->receive after 1->W(N-1) end end end,ok=Wait(3000),'
                        'false=erlang:check_old_code(M),{module,M}=code:load_binary(M,F,B),'
                        'R=erlang:check_process_code(P,M),P!wake,'
                        "receive {'DOWN',T,process,P,normal}->ok after 4000->error(missing_down) end,"
                        'S=code:soft_purge(M),Values={R,S},'
                        f'ok=file:write_file("{label}.etf",term_to_binary(Values)),'
                        f'io:format("~w~n",[Values]),{{true,true}}=Values,io:format("{name} ok~n"),halt().')
            config = oracle(int(mode[-1]))
            argv = [otp/"bin"/("erl"+suffix), "-noshell", "-noinput", "-pa", images, "-eval", code]
        else:
            config = dict(env, PATH="")
            argv = [dotnet,folder/"Probe.dll",name,images]
        try:
            lines = invoke(label, argv, config)
            assert etf.stat().st_size and lines.count(name+" ok") == 1
            entry[mode] = "ok"
            if mode == "mixed":
                entry["exact"] = lines.count("exact "+name+" True") == 1
        except (AssertionError,subprocess.CalledProcessError,subprocess.TimeoutExpired) as error:
            entry[mode] = str(error)
            failures.append(label)
        if etf.exists(): entry[mode+"Sha256"] = sha(etf)
        print(label, "failed" if label in failures else "ok", flush=True)
    if entry.get("otp1Sha256") != entry.get("otp2Sha256"):
        failures.append("repeatability-"+name)
        entry["repeatability"] = "different"
    report["cases"].append(entry)
    (work/"matrix.json").write_text(json.dumps(report, indent=2)+"\n", encoding="utf-8")
if failures: raise SystemExit("Failed: "+", ".join(failures))
