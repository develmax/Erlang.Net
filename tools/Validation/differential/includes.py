"""Check include_lib selection against OTP. Pass a local feed to execute both CLR hosts."""
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

import library_roots

erl, cli, *feeds = [Path(p).resolve(strict=True) for p in sys.argv[1:]]
here = Path(__file__).resolve().parent
root = Path(tempfile.mkdtemp(dir=Path("artifacts").resolve()))
print(root, flush=True)
results = {}
cases = [
    ("unique", "garden", ["garden-1"]),
    ("ambiguous", "garden", ["garden-1", "garden-2"]),
    ("exact", "garden", ["garden", "garden-1", "garden-2"]),
    ("hyphen", "herb-pot", ["herb-pot-1"]),
    ("underscore", "herb_pot", ["herb_pot-1"]),
    ("numeric", "garden", ["garden-1.10", "garden-1.9"]),
    ("prefix", "garden", ["garden-2", "garden-2.0"]),
    ("wide", "garden", ["garden-100000000000000000000", "garden-99999999999999999999"]),
    ("deep", "garden", ["garden-3.1.2.3.10", "garden-3.1.2.3.9"]),
    ("tie", "garden", ["garden-1.02", "garden-1.2"]),
    ("zero", "garden", ["garden-0", "garden"]),
    ("suffix", "garden", ["garden-9", "garden-2-beta"]),
    ("dotted", "garden", ["garden-1..10", "garden-1.9"]),
    ("no_header", "garden", ["garden-1", "garden-2"]),
    ("no_ebin", "garden", ["garden-1", "garden-2"]),
    ("local", "garden", ["garden-1", "garden-2"]),
]


cases.extend((name, "garden", []) for name in library_roots.layouts)
paths = {}


def run(work, *command):
    libraries = paths.get(work, str(work / "lib"))
    if command[0] == cli and work.name.startswith("explicit_"):
        libraries = os.pathsep.join(reversed(libraries.split(os.pathsep)))
    status = subprocess.run(command, cwd=work, env=dict(os.environ, ERL_LIBS=libraries,
                            TEMP=str(work), TMP=str(work)), timeout=120,
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    return {"exit": status.returncode,
            "log": status.stdout.decode(errors="replace").strip().replace(str(root), "$RUN")}


def execute_native(work, expression):
    return run(work, erl, "+S", "2", "-noshell", "-eval", expression + ",halt().")


def term(observation):
    match = re.search(r"^ETF (\S+)", observation["log"], re.M)
    return match[1] if match and observation["exit"] == 0 else None


def save():
    (root / "includes.json").write_text(json.dumps(results, indent=2))


for case, app, dirs in cases:
    module = "seed_" + case
    work = root / case
    lib = work / "lib"
    row = results[case] = {"headers": {}}
    arguments = [lib]
    if case in library_roots.layouts:
        roots = library_roots.prepare(work, case, row)
        paths[work] = os.pathsep.join(map(str, roots))
        arguments = [paths[work]] if case.startswith("explicit_") else []
    for answer, directory in enumerate(dirs, 51):
        base = lib / directory
        base.mkdir(parents=True)
        if case != "no_ebin" or directory != dirs[-1]:
            (base / "ebin").mkdir()
        if case != "no_header" or directory != dirs[-1]:
            (base / "include").mkdir()
            (base / "include/settings.hrl").write_text(f"-define(ANSWER, {answer}).\n")
            row["headers"][directory] = answer
    if case == "local":
        local = work / app / "include"
        local.mkdir(parents=True)
        (local / "settings.hrl").write_text("-define(ANSWER, 99).\n")
        row["headers"]["local"] = 99
    source = work / (module + ".erl")
    source.write_text(f'-module({module}).\n-export([value/0]).\n'
                      f'-include_lib("{app}/include/settings.hrl").\nvalue() -> ?ANSWER.\n')
    native = work / (module + ".beam")
    beam = root / native.name
    clr = root / (module + ".g.cs")
    invoke = f'V={module}:value(),io:format("VALUE ~p~nETF ~s~n",[V,base64:encode(term_to_binary(V))])'
    row["otp"] = execute_native(work, f'case compile:file("{source.name}",[deterministic,report]) of '
                                f'{{ok,{module}}}->ok; _->halt(1) end,' + invoke)
    row["clr"] = run(work, cli, "compile", source, clr, *arguments)
    row["beam"] = run(work, cli, "compile-beam", source, beam, *arguments)
    if case in ("first_root", "archive_overlay"):
        for option in ("-pa", "-pz"):
            target = work / (option[1:] + ".beam")
            row[option] = run(work, cli, "compile-beam", source, target, option, ".")
            row[option]["sameBytes"] = (native.exists() and target.exists()
                                        and native.read_bytes() == target.read_bytes())
    if case in ("hyphen", "no_header", "no_ebin") or case in library_roots.rejections:
        row["match"] = all(row[k]["exit"] == 1 and "include" in row[k]["log"].lower()
                           for k in ("otp", "beam", "clr")) and not any(p.exists() for p in (native, beam, clr))
    else:
        row["match"] = bool(term(row["otp"]) and native.exists() and beam.exists() and clr.exists()
                            and not row["beam"]["exit"] and not row["clr"]["exit"])
        if row["match"]:
            row["sameBytes"] = native.read_bytes() == beam.read_bytes()
            row["erts"] = execute_native(root, invoke)
            row["match"] = row["sameBytes"] and term(row["erts"]) == term(row["otp"])
    for option in ("-pa", "-pz"):
        if option in row:
            row["match"] &= row[option]["exit"] == 0 and row[option]["sameBytes"]
    print(case, row["otp"]["log"].splitlines()[:1], row["match"], flush=True)
    save()

if feeds:
    feed, = feeds
    for file in ["Host.cs", "Probe.csproj"]:
        shutil.copy(here / file, root)
    build = run(root, "dotnet", "build", "Probe.csproj", "-m:1", "--source", feed, "--packages", root/"packages")
    if build["exit"]:
        sys.exit(build["log"])
    for case, row in results.items():
        if not term(row["otp"]):
            continue
        for host in ["clr", "beam"]:
            result = run(root, "dotnet", "bin/Debug/net10.0/Probe.dll", host, "seed_" + case)
            row["dotnet_" + host] = result
            row["match"] &= term(result) == term(row["otp"])
        print(case, "CLR hosts", row["match"], flush=True)
        save()

sys.exit(int(not all(row["match"] for row in results.values())))
