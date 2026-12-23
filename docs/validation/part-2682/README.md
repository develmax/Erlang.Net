# Interop command forwarding

[Windows run 51430524355](https://github.com/develmax/Erlang.Net/actions/runs/51430524355) reported PASS Orders clr and PASS Orders beam, both returning 42. PowerShell then passed separate arguments for -m: and 1 to MSBuild. This raised MSB1008 before compiling Interop.slnx. The cache lifetime fix passed.

Repeat with `pwsh -File examples/Interop/run-sketches.ps1`. The expected output includes the gate, counter and restart assertions and two Host passes. The independent packaging job checks the isolated feed and archives.
