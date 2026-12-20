"""Separate compiler decision probes. No execution or corpus credit."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

erl, cli = [Path(p).resolve(strict=True) for p in sys.argv[1:]]
root = Path(tempfile.mkdtemp(dir=Path("artifacts").resolve()))
results = {}
for case, app, dirs in [
    ("unique", "garden", ["garden-1"]),
    ("ambiguous", "garden", ["garden-1", "garden-2"]),
    ("exact", "garden", ["garden", "garden-1", "garden-2"]),
    ("hyphen", "herb-pot", ["herb-pot-1"]),
    ("underscore", "herb_pot", ["herb_pot-1"]),
]:
    work = root / case
    lib = work / "lib"
    for directory in dirs:
        base = lib / directory
        (base / "ebin").mkdir(parents=True)
        (base / "include").mkdir()
        (base / "include/settings.hrl").write_text("-define(ANSWER, 52).\n")
    source = work / "seed.erl"
    source.write_text('-module(seed).\n-export([value/0]).\n'
                      f'-include_lib("{app}/include/settings.hrl").\nvalue() -> ?ANSWER.\n')
    row = results[case] = {}
    for mode, command in [
        ("otp", [erl, "+S", "2", "-noshell", "-eval",
                 'case compile:file("seed.erl",[deterministic,report]) of {ok,seed}->halt();_->halt(1) end.']),
        ("clr", [cli, "compile", source, "seed.g.cs", lib]),
        ("beam", [cli, "compile-beam", source, "generated.beam", lib]),
    ]:
        status = subprocess.run(command, cwd=work, env=dict(os.environ, ERL_LIBS=str(lib),
                                TEMP=str(work), TMP=str(work)), timeout=60,
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        row[mode] = {"exit": status.returncode,
                     "log": status.stdout.decode(errors="replace").replace(str(root), "$RUN")}
    print(case, [v["exit"] for v in row.values()], flush=True)
(root/"includes.json").write_text(json.dumps(results, indent=2))
print(root)
