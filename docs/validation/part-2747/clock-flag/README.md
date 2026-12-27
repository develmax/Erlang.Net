# Time offset finalization and clock changes

Run from the repository root with the sibling `managed/NoOriginal.targets`.

```powershell
py -3 <folder>/run.py <sdk>/dotnet.exe <otp>/bin/escript.exe --observe-correction
```

The runner checks OTP 29.2.1, compiles the Erlang probe with the matching compiler, runs fresh VMs and retains ETF replies, stdout, stderr and isolated .NET outputs below artifacts. The .NET processes run with an empty PATH and cleared Erlang settings. The strict build verifies the managed erlang source, checks for BEAM files, engine and retained helpers, then checks the runtime guard. The separate mixed build invokes the compiled Erlang caller through the interpreter.

| OTP arguments | TimeWarpMode | Initial | First finalize | Second finalize | CHANGE messages |
| --- | --- | --- | --- | --- | ---: |
| `+S 2:2` | MultiTimeWarp, default | volatile | volatile | volatile | 0 |
| `+S 2:2 +C single_time_warp` | SingleTimeWarp | preliminary | preliminary | final | 6 |
| `+S 2:2 +C no_time_warp` | NoTimeWarp | final | final | final | 0 |

Each profile checks 14 malformed values with their complete erlang:system_flag frame and state after each failure. It checks the live monitor and priority lists, service name, tag, native offset and reference of each signal, repeat finalization, alias replies, demonitor state, absence of leftover notifications, child visibility and the local relationship between monotonic and system time. Reading a dynamic offset compares values within each VM. Different VMs can sample different host times.

The three alias modes follow the lifecycle checks in OTP-29.2.1 `erts/emulator/test/process_SUITE.erl` monitor_time_offset_alias. The probe uses self messages. The permanent regression exchanges alias and PID messages between local actors. Neither executes the upstream peer-node suite.

The optional periodic check injects a 30 second difference only inside an isolated managed VM. It checks the first change and waits for the real 60 second timer to publish the correction and notify the same monitor again. It makes no change to the host clock. The permanent tests additionally cover simultaneous single-warp finalizers, independent runtimes, custom tag custody across collection, an insignificant difference, a backward adjustment and shutdown racing a correction.

The implementation follows OTP-29.2.1 `erts/emulator/beam/bif.c`, `erl_bif_info.c` and `erl_time_sup.c` for the flags, modes, state transition and monitor protocol. Managed correction compares host wall time with Stopwatch, using the narrowest of three samples and a minimum 100 microsecond threshold. The full ERTS drift controller, the +c options, OS timer resolution differences and communication with remote nodes remain outside this evidence.
