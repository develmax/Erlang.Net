"""Materialize the six managed production projects without original sources or the BEAM engine."""
from pathlib import Path
from shutil import copy2
import subprocess
from sys import argv

if len(argv) != 2:
    raise SystemExit("Usage: strip.py FRESH_DESTINATION")
destination = Path(argv[1]).resolve()
destination.mkdir(parents=True, exist_ok=False)
projects = ["src/Runtime/" + name for name in
            ("Erlang.Terms", "Erlang.Serialization", "Erlang.Beam.Format", "Erlang.Runtime.Core")]
projects += ["src/Otp/Managed/" + name for name in ("Erlang.Otp.Stdlib", "Erlang.Otp.Kernel")]
projects += ["src/RuntimePackages.props", "Directory.Build.props", "Directory.Build.targets", "global.json"]
names = subprocess.check_output(["git", "ls-files", "--cached", "--others", "--exclude-standard",
                                 "-z", "--", *projects]).decode().split("\0")[:-1]
for name in names:
    if Path(name).suffix.lower() == ".beam" or "Erlang.Runtime.Beam/" in name:
        raise SystemExit(f"Unexpected input {name}")
    output = destination / name
    output.parent.mkdir(parents=True, exist_ok=True)
    copy2(name, output)
print(len(names), "files copied")
