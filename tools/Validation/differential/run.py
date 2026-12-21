"""Windows differential probe. Run from repository root with erl, installed CLI and local feed."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

here = Path(__file__).resolve().parent
erl, cli, feed = map(lambda p: Path(p).resolve(strict=True), sys.argv[1:])
Path("artifacts").mkdir(exist_ok=True)
root = Path(tempfile.mkdtemp(dir=Path("artifacts").resolve()))
print(root, flush=True)
os.environ.update(TEMP=str(root), TMP=str(root), DOTNET_CLI_HOME=str(root), DOTNET_NOLOGO="1", DOTNET_GENERATE_ASPNET_CERTIFICATE="false")
native = root / "native"
native.mkdir()
src = root / "src"
shutil.copytree(here.parent / "cli-files", src)
for path in here.glob("*.erl"):
    shutil.copy(path, src)
for old, new in [('river', 'brook'), ('lantern', 'signal')]:
    (src / (new+'.erl')).write_text((src / (old+'.erl')).read_text().replace(old, new))
for path in src.glob("*.erl"):
    path.write_bytes(path.read_bytes().replace(b"\r\n", b"\n"))
lib = src / "lib"
(lib / "sample-1/ebin").mkdir(exist_ok=True)
os.environ["ERL_LIBS"] = str(lib)
os.environ["DOTNET_CLI_UI_LANGUAGE"] = "en"
deps = {"tinyapp": ["river", "worker"], "bundle": ["river", "worker", "channel"], "linked": ["river"]}
negative = dict(noheader="include", unbound="unbound", missing="include", mismatch="source basename|does not match file name",
                broken="merl|transform", unknown="transform")
rows = {}


def call(*args):
    try:
        p = subprocess.run(args, cwd=root, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                           timeout=60, encoding="utf8", errors="replace")
        return dict(exit=p.returncode, log=p.stdout.strip().replace(str(root), "$RUN")
                    .replace(root.as_posix(), "$RUN").replace(root.as_posix()[0].lower()+root.as_posix()[1:], "$RUN"))
    except subprocess.TimeoutExpired:
        return dict(exit=-1, log="timeout")


def otp(expr):
    return call(erl, "+S", "2", "-noshell", "-eval", expr + ",halt().")


def digest(file):
    return hashlib.sha256(file.read_bytes()).hexdigest()


def chunks(file):
    data = file.read_bytes()
    assert data[:4] == b"FOR1" and data[8:12] == b"BEAM"
    pos, result = 12, {}
    while pos < len(data):
        key = data[pos:pos+4].decode()
        n = int.from_bytes(data[pos+4:pos+8], "big")
        pos += 8
        result[key] = hashlib.sha256(data[pos:pos+n]).hexdigest()
        pos += (n+3) & ~3
    assert pos == len(data)
    return result


for path in sorted(src.glob("*.erl")):
    m = path.stem
    row = rows[m] = dict(source=digest(path), dependencies=deps.get(m, []))
    for backend, output in [('otp', native/(m+'.beam')), ('clr', root/(m+'.g.cs')),
                            ('beam', root/(m+'.beam'))]:
        if backend == "otp":
            build = otp(f'case compile:file("{path.as_posix()}",[deterministic,{{outdir,"native"}},report]) '
                        f'of {{ok,{m}}} -> ok; _ -> halt(1) end')
        else:
            build = call(cli, "compile" if backend == "clr" else "compile-beam", path, output, lib)
        build["artifact"] = output.exists()
        if output.exists():
            build["sha256"] = digest(output)
        row[backend] = dict(build=build)
    row["dotnetBeam"] = dict(build="beam")
    if (native/(m+'.beam')).exists() and (root/(m+'.beam')).exists():
        a, b = [chunks(d/(m+'.beam')) for d in (native, root)]
        row["differentChunks"] = sorted(k for k in a.keys() | b.keys() if a.get(k) != b.get(k))
        row["sameBytes"] = row["otp"]["build"]["sha256"] == row["beam"]["build"]["sha256"]
    print(m, [row[k]["build"]["exit"] for k in ("otp","clr","beam")], flush=True)

shutil.copy(here/"Host.cs", root)
shutil.copy(here/"Probe.csproj", root)
build = call("dotnet", "build", "Probe.csproj", "-m:1", "--source", feed,
             "--packages", root/"packages")
report = dict(options=["deterministic"], otpRelease=(erl.parents[1]/"releases/29/OTP_VERSION").read_text().strip(),
              packages={p.name:digest(p) for p in feed.glob("Erlang.Net.*.nupkg")},
              otpVersion=otp('io:format("~s",[erlang:system_info(system_version)])'),
              roslyn=build, rows=rows)
out = root/"report.json"
out.write_text(json.dumps(report, indent=2))
if build["exit"]:
    sys.exit(build["log"][:1500])

for m, row in rows.items():
    names = row["dependencies"] + [m]
    for k in ("otp","clr","beam","dotnetBeam"):
        item = row[k]
        source = "beam" if k == "dotnetBeam" else k
        if any(rows[n][source]["build"]["exit"] or not rows[n][source]["build"]["artifact"] for n in names):
            item["excluded"] = "compilation failed for module or dependency"
            continue
        if k in ("otp","beam"):
            prefix = "native/" if k == "otp" else ""
            expr = "".join(f'case code:load_abs("{prefix}{n}") of {{module,{n}}} -> ok; '
                           '{error,on_load_failure} -> io:format("REJECT on_load~n"),halt(2); '
                           'Other'+n+' -> io:format("~p",[Other'+n+']),halt(3) end,' for n in names)
            run = otp(expr + f'V={m}:value(),io:format("ETF ~s~nVALUE ~w~n",[base64:encode(term_to_binary(V)),V])')
        else:
            run = call("dotnet", "bin/Debug/net10.0/Probe.dll", "clr" if k=="clr" else "beam", *names)
        item["run"] = run
        match = re.search(r"^ETF (\S+)", run["log"], re.M)
        if match and not run["exit"]:
            item["term"] = match[1]
    if m == "tinyapp":
        report["selectedApplication"] = {
            mode: call("dotnet", "bin/Debug/net10.0/Probe.dll", mode, *names)
            for mode in ("selected-clr", "selected-beam")
        }
        for run in report["selectedApplication"].values():
            term = re.search(r"^ETF (\S+)", run["log"], re.M)
            run["match"] = bool(not run["exit"] and term and term[1] == row["otp"].get("term"))
    if m in negative:
        # Both BEAM hosts consume the same compiler output. No VM runs on rejection.
        for k in ("otp","clr","beam","dotnetBeam"):
            b = row["beam" if k == "dotnetBeam" else k]["build"]
            row[k]["match"] = bool(b["exit"] == 1 and not b["artifact"] and
                                   re.search(negative[m], b["log"], re.I))
    else:
        for k in ("otp","clr","beam","dotnetBeam"):
            item = row[k]
            if m == "denied":
                r = item.get("run", {})
                item["match"] = r.get("exit") == 2 and "REJECT on_load" in r["log"]
            else:
                a, b = row["otp"].get("term"), item.get("term")
                item["match"] = bool(a and b and (a == b or otp(
                    f'true = binary_to_term(base64:decode("{a}")) =:= binary_to_term(base64:decode("{b}"))'
                )["exit"] == 0))
    print(m, [k for k,v in row.items() if isinstance(v,dict) and v.get("match") is False], flush=True)
    out.write_text(json.dumps(report, indent=2))
sys.exit(int(not all(v["match"] for v in report["selectedApplication"].values()) or any(r.get("sameBytes") is False for r in rows.values()) or any(v.get("match") is False for row in rows.values() for v in row.values() if isinstance(v,dict))))
