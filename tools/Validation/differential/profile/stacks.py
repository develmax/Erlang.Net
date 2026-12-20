"""Run after run.py with its printed directory and the built Reader.dll."""
from pathlib import Path
import os
import subprocess
import sys

root, reader = [Path(a).resolve(strict=True) for a in sys.argv[1:]]
for name in ("conditional", "plain", "repeated", "river"):
    trace = name+".nettrace"
    subprocess.run(["dotnet", "bin/Release/net10.0/Probe.dll", name, "10000"], cwd=root,
                   env=dict(os.environ, DOTNET_EnableEventPipe="1", DOTNET_EventPipeOutputPath=trace,
                            DOTNET_TieredCompilation="0"), check=True)
    subprocess.run(["dotnet", reader, trace, name+".json"], cwd=root, check=True)
