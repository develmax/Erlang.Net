# Queue identity and allocation

The Release catalog first failed `oracle/compiled-module/queue/core/ordering` at the 15-second harness deadline. The unchanged fixture eventually succeeded on a separate run. That timing result alone could not establish a semantic defect.

The [sharing witness](../../../../tests/Erlang.Tests/Resources/Beam/queue_custody.erl) starts with a reference, binary, node-shaped atom and shared list tails. It retains the original queue across two real collections. OTP 29.2.1 returned six true values. Before the change each of the source evaluator, compiled generated C# and original caller BEAM on .NET returned six false values with the C# queue. The implementation of `queue:in/2` and the nonempty-front branch of `queue:out/1` in lib/stdlib/src/queue.erl retains the original payload and tail edges.

The opaque registration had detached the input graph. These two operations now use the existing reviewed C# registration. A guest call can build its result on top of validated local values, while host calls retain the opaque boundary. The permanent [regressions](../../../../tests/Erlang.Tests/Compiler/Integration/QueueCustodyChecks.cs) exercise all three callers, validate the returned term and check local node discovery. An immutable list or tuple can skip node discovery only with a constructor proof limited to nil, immediate integers and recursively proved local children. The reader rechecks the live physical block, heap and runtime registry. Atoms, PIDs, foreign blocks and expired storage follow the original path. Resource retention and tracing of collector edges are unchanged.

## Measurements

[Development observations](development.json) include the original failure context, both identity results, generated source hashes, cumulative CLR allocation deltas, CPU times, elapsed times and EventPipe leaf samples. The first trace includes 1,246 samples in literal capture, 859 in node publication, 804 in binary retention, 557 in known-node traversal and 523 in payload copying. The second trace exposed repeated list walks after removing the detached copies. Both development variants were rebuilt Runtime and Stdlib overlays on the original test output. The [final observations](results.json) use a clean integrated Release output without tracing, all 220 selected tests, and the recompiled deterministic OTP witness.

| Generated caller, 1,024 elements | Process-wide CLR bytes allocated during execution |
| --- | ---: |
| Initial integrated build | 5,347,235,888 |
| Reviewed queue calls | 405,582,792 |
| Reviewed calls and local discovery proof | 144,378,024 |
| Final independent Release run | 144,497,072 |

The profile replaces the size constant in the ordering fixture and checks its expected result at every size. The generated C# SHA-256 values agree across all variants at each size. Preparation is outside the measured interval. The deltas include work on other threads in the process. They do not measure retained memory, native allocation, ERTS heap consumption or a universal speedup. The unchanged catalog timeout is still enforced.

## Reproduction

From the repository root, pass the rebuilt test directory, pinned SDK host, OTP 29.2.1 escript and a fresh output directory to [run.py](run.py). The script compares the deterministic BEAM with the resource, runs the OTP witness separately and verifies the selected names and all DLL hashes. For profiling, enable the .NET SampleProfiler and Runtime providers for the Probe execution only. The existing [trace reader](../../../../tools/Validation/differential/profile/reader) extracts leaf counts. No new runtime dependency is required.
