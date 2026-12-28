# kernel_refc and maps:map/2 comparison

Run from the repository root. The validation folders `kernel-refc` and
`managed` should be siblings. The latter contains the build-time resource
exclusion for the managed-only execution checks.

```powershell
py -3 <folder>/run.py <sdk>/dotnet.exe <otp>/bin/escript.exe <otp-git-checkout>
```

The script verifies the OTP 29.2.1 installation and the three original module
images, extracts the unmodified `lib/kernel/test/kernel_SUITE.erl` from the
pinned tag, checks its digest, compiles it with that installation and runs
`kernel_SUITE:refc([])`. This calls the upstream test case directly. Common Test
suite setup, other test cases and the general OTP boot sequence are outside this
probe. The OTP interpreter and compiler run only during oracle preparation.

The original `kernel_refc` imports VM BIFs, `gen_server:start_link/4`,
`gen_server:call/3`, `erts_internal:scheduler_wall_time/1`, `maps:map/2`
and `maps:remove/2`. The probe checks this import set, the eight non-metadata
exports and each explicitly selected backend. The managed service requires
`RuntimeModuleSelection.Managed("kernel_refc", ["erts_internal", "gen_server", "maps"])`.
Select those dependencies and the required service modules, including `gen`,
`proc_lib`, `sys` and `lists`, before calling `kernel_refc:start_link/0`.
Selection itself does not boot the service.

| Lane | kernel_refc | gen and proc_lib | Test driver |
| --- | --- | --- | --- |
| strict | Managed | Managed | C# only |
| suite | Managed | Managed | C# and the unmodified upstream BEAM test |
| hybrid | Managed | BEAM | C# and the unmodified upstream BEAM test |
| original | BEAM | BEAM | C# and the unmodified upstream BEAM test |

Each .NET lane runs in a fresh process with PATH and Erlang runtime variables
cleared. The strict lane builds separately without retained OTP resources,
verifies the absence of BEAM files and of the interpreter assembly and checks
the runtime's managed-only assertion. It receives only the oracle ETF data.
The other three lanes also select managed `timer` for the upstream test.
Those lanes explicitly permit the original gen and proc_lib images to resolve
imports outside the startup set through the registry. Only the exercised calls
are covered.

The oracle produces 40 direct calls and 19 calls to the live service. They
cover reference counts, large integers, malformed states, invalid arguments,
monitor cleanup, callbacks, scheduler flag wrappers, duplicate startup, state
queries, and maps:map/2 errors on both maps and iterators. The .NET driver
compares the resulting Erlang terms with exact equality. Stack comparison
keeps the guest prefix through the boundary with the oracle harness. Only
dynamic PIDs, references and functions are represented symbolically. Reference
aliases preserve identity across each group of calls. Local functions retain
their module, name, arity, index, uniqueness values and captured environment.

Twelve clients acquire twice each. Exactly one client must observe a disabled
resource, every owner must have one distinct monitor, and server GC must
preserve the complete state. After clients exit the service must drop all
monitors and counters and disable wall time. Every client must terminate
normally. Shutdown and unregistration are checked on .NET.

Heap, total heap and stack samples are in words. The OTP memory sample is in
bytes. The CLR allocation delta includes the entire process during this bounded
workload. It does not measure retained memory or establish matching OTP
accounting. The optional `--process-memory` gate additionally calls
`process_info(Server, memory)` on .NET and requires a positive integer. The
baseline runtime raises `badarg` for that selector. The ordinary run prints
`unmeasured` for that value. The probe checks the supported size invariants and
GC information without assuming equality of the two runtimes' heap sizes or
timing.

All outputs, original inputs and per-process logs stay in the printed
`artifacts/kernel-refc-*` directory. The upstream case has its own two fixed
100 ms waits. Any failure terminates the comparison and preserves the trace.
