"""Copy the six indexed managed production projects into a new, image-free directory."""
from pathlib import Path
from shutil import copy2
import subprocess
from sys import argv

if len(argv) != 2:
    raise SystemExit("Usage: strip.py NEW_ARTIFACT_DIRECTORY")
root = Path.cwd().resolve()
destination = Path(argv[1]).resolve()
if not destination.is_relative_to(root / "artifacts") or destination == root / "artifacts":
    raise ValueError(destination)
projects = ["src/Runtime/" + name for name in
            ("Erlang.Terms", "Erlang.Serialization", "Erlang.Beam.Format", "Erlang.Runtime.Core")]
projects += ["src/Otp/Managed/" + name for name in ("Erlang.Otp.Stdlib", "Erlang.Otp.Kernel")]
projects += ["src/RuntimePackages.props", "Directory.Build.props", "Directory.Build.targets", "global.json"]
if subprocess.check_output(["git", "diff", "--name-only", "--", *projects]):
    raise ValueError("Working copy differs from the selected source snapshot")
entries = subprocess.check_output(["git", "ls-files", "--cached", "-z", "--", *projects])
names = [Path(p.decode()) for p in entries.split(b"\0") if p and not p.lower().endswith(b".dll")]
if len([name for name in names if name.suffix == ".csproj"]) != 6:
    raise ValueError("Expected six production projects")
destination.mkdir(parents=True, exist_ok=False)
for name in names:
    if name.is_absolute() or name.resolve(strict=True) != root / name or name.suffix.lower() == ".beam":
        raise ValueError(name)
    output = destination / name
    output.parent.mkdir(parents=True, exist_ok=True)
    copy2(name, output)
    if name.read_bytes() != output.read_bytes():
        raise IOError(name)
print(len(names), "files copied")
