# Generator dependency probe

[Examples job](https://github.com/develmax/Erlang.Net/actions/runs/51432432592/job/158928536576) built App and Generator, then Roslyn failed to load Erlang.Runtime.Clr. The secondary CS8795 diagnostics concerned missing generated methods. The build had produced all three split assemblies.

Run `pwsh -File examples/Interop/run-sketches.ps1` on a clean checkout. Confirm the analyzer can load its dependencies and Pure/bin/Release/net10.0 contains no Erlang DLLs.
