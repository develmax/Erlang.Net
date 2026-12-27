# CPU topology flag and warnings

From the repository root after applying the topology patch and prior runtime changes, with `managed/NoOriginal.targets` available as a sibling, run

```powershell
py -3 <folder>/run.py <sdk>/dotnet.exe <otp>/bin/escript.exe
```

The oracle uses OTP 29.2.1 and two normal schedulers. It runs the default warning mapping and the +W i and +W e mappings. The strict .NET build omits the interpreter, retained resources and BEAM files. It selects managed erlang for the default mapping and the managed runtime registry with ProcessRuntimeOptions for the other mappings. The mixed lane uses the default mapping and the compiled BEAM wrapper used by the reference. The runner clears Erlang settings and PATH during .NET replay and retains stdout, stderr, ETF and binaries in a fresh artifacts directory.

Each profile checks 84 calls, 50 errors and 33 deprecation notices. It compares previous and current values across the external and internal topology flags and the direct helper. Cases cover logical ID boundaries, node, processor, core and thread groups, duplicate IDs, duplicate paths, malformed lists, bad tags and range failures. The invalid helper and the public trap report the same set_cpu_topology frame and badarg_with_info location, while the internal operation uses its original system_flag frame. The oracle checks actual PID, group leader, timestamp type and map arity within each VM. It serializes the level, format, text and error_logger metadata for direct comparison.

The first internal setter must return the VM's current used topology. The probe then starts both VMs from the same explicit one-row topology and checks that clearing the definition restores the local view. The integrated Windows implementation detects topology when the processor group can be described fully and otherwise reports undefined. See the [binding probe](../cpu-binding/README.md) for physical readings.

The implementation shares existing managed conversion, validation, source metadata and emulator warning delivery. The reference is OTP-29.2.1 `erts/emulator/beam/bif.c` lines 5272–5283, `erl_cpu_topology.c` lines 1348–1485 and `erts/preloaded/src/erlang.erl` set_cpu_topology/1. The deprecation text is reproduced from that Apache-2.0 source.
