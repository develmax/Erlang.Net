"""Run from repository root with OTP erl, installed erlang CLI and package feed."""
import hashlib
import json
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import tempfile
import time

here = Path(__file__).resolve().parent
erl, cli, feed = [Path(a).resolve(strict=True) for a in sys.argv[1:]]
Path("artifacts").mkdir(exist_ok=True)
root = Path(tempfile.mkdtemp(dir=Path("artifacts").resolve()))
print(root, flush=True)
os.environ.update(TEMP=str(root), TMP=str(root), DOTNET_CLI_HOME=str(root),
                  DOTNET_NOLOGO="1", DOTNET_GENERATE_ASPNET_CERTIFICATE="false",
                  DOTNET_TieredCompilation="0")
cases = ["conditional", "plain", "repeated", "river"]
clr_n, otp_n = 5000, 500000


def run(*args):
    start = time.perf_counter_ns()
    p = subprocess.run(args, cwd=root, capture_output=True, timeout=180)
    elapsed = time.perf_counter_ns() - start
    if p.returncode:
        sys.exit((p.stdout + p.stderr).decode(errors="replace"))
    return elapsed, p.stdout.decode(errors="replace").strip()


def otp(expr):
    return run(erl, "+S", "2", "-noshell", "-eval", expr + ",halt().")


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


report = dict(os=platform.platform(), cpu=platform.processor(), logical=os.cpu_count(),
              sdk=run("dotnet", "--version")[1], runtimes=run("dotnet", "--list-runtimes")[1],
              python=platform.python_version(), clrN=clr_n, otpN=otp_n, warmup=500,
              otp=(erl.parents[1]/"releases/29/OTP_VERSION").read_text().strip(),
              erts=otp('io:format("~s",[erlang:system_info(system_version)])')[1],
              packages={p.name:sha(p) for p in feed.glob("Erlang.Net.*.nupkg")},
              inputs={}, trials=[])
assert report["otp"] == "29.2.1"
for name in cases:
    src = (here.parent.parent/"cli-files" if name in cases[:2] else here.parent)/(name+".erl")
    data = src.read_bytes().replace(b"\r\n", b"\n")
    (root/src.name).write_bytes(data)
    report["inputs"][name] = hashlib.sha256(data).hexdigest()
for src in (here/"Program.cs", here/"p2bench.erl", here.parent/"Probe.csproj"):
    shutil.copy(src, root)
otp('{ok,p2bench}=compile:file("p2bench",[report])')
for trial in range(3):
    rows = {}
    order = cases[trial:] + cases[:trial]
    for name in order:
        rows[name] = dict(cli=run(cli, "compile", name+".erl", name+".g.cs")[0],
                          otpCompile=otp(f'{{ok,{name}}}=compile:file("{name}",[deterministic,report])')[0])
    build = run("dotnet", "build", "Probe.csproj", "-c", "Release", "-m:1", "-t:Rebuild",
                "--source", feed, "--packages", root/"packages")[0]
    report["trials"].append(dict(build=build, rows=rows))
    for name in order:
        print(trial, name, flush=True)
        value, load, cold, hot, calls, words, size = otp(f'p2bench:run({name},{otp_n})')[1].split()
        assert int(calls) == otp_n + 1
        clr = json.loads(run("dotnet", "bin/Release/net10.0/Probe.dll", name, str(clr_n))[1])
        assert clr["etf"] == value, (name, clr, value)
        rows[name].update(clr=clr, otp=dict(etf=value, load=int(load), cold=int(cold),
                          hot=int(hot), calls=int(calls), words=int(words), wordSize=int(size)))
        (root/"raw.json").write_text(json.dumps(report, indent=2)+"\n")
