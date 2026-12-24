# Part 2707 — Shared binary limits after collection

Windows x64, OTP 29.2.1, .NET SDK 10.0.405. Run the pinned escript executable on [shared.escript](shared.escript) and compare with [otp.txt](otp.txt). The matching [runtime cases](../../../tests/Erlang.Tests/Runtime/Processes/Lifecycle/SharedBinaryHeapChecks.cs) run inside runtime/process-info-default-supported-subset-public-registration using the owned-term test profile.

The matrix covers four payloads, three placements and three policies. A 1 MiB binary contributes 131,072 words on this platform. A 100-byte slice keeps the backing, a 32-byte slice is copied, and a message with two occurrences retains two headers. The payload is either stored in the process dictionary or left queued while the process receives a separate ready marker. Off-heap messages remain outside the process heap. For survivors the oracle records binary sizes and whether heap_size equals total_heap_size.

The first managed run killed a single retained binary and a 100-byte slice at 200,000 words. Dictionary insertion temporarily raised the count from 131,072 to 262,144 before the next sweep. The runtime now evaluates shared headers after a committed collection and on-heap message import. It excludes detached off-heap queues and avoids counting frames on the same process slab twice. The runtime checks exit reasons and surviving binary rows for all 36 cases and heap equality for queued survivors.

[Focused tests](targeted.json) and [additional tests](extra.json) cover 373 distinct cases of 10,746. Replay each report's ExactCases with repeated --case arguments. The 36 scenarios are nested in one case. The [paired rerun](report.json) used the unchanged [Part 2706 inputs](../part-2706/README.md) and passed 3,532 comparisons per route. [Source bindings](pins.json) passed. Readiness uses the historical Part 2649 full input.

No new native ABI functions. These checks do not establish parity for NIF resource binaries, writable backing changes, minor collection timing, GC peaks, exact allocator sizes, other architectures or distributed queues.
