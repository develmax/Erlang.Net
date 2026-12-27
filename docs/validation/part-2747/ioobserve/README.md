# Statistics IO replies

Use `py -3 docs/validation/part-2747/statistics/run.py <dotnet.exe> <escript.exe> --trace-io` from the repository root. The sibling `statistics` runner owns compilation, hashing and independent strict and mixed launches. Use `--reductions` to include the publication checks as well. `--debug` repeats the comparison on Debug binaries. The two service profiles use an explicitly selected C# erts_internal with a running managed kernel_refc.

## Reference and implementation

[OTP 29.2.1 io.c](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/io.c#L4931-L5025) requests one reply per normal scheduler, including those outside the current online set. Every scheduler sends `{Reference, SchedulerId, Input, Output}`. Activity outside normal schedulers is included once on the initiating scheduler. [erts_internal:gather_io_bytes/2](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/preloaded/src/erts_internal.erl#L158-L173) selectively receives those tuples and returns the summed byte totals. The OTP and local source use Apache-2.0. Reuse the existing .NET normal callbacks, VM counter lock, scheduler execution markers, permitted driver turn, Erlang receive, source admission and trap retirement. No external dependency, driver binary or process launcher was added.

Previously `statistics(io)` read aggregate counters and skipped the system messages. This is observable through `erlang:trace(Pid,true,['receive',...])`. The old mixed caller recorded no replies in `artifacts/ioobserve/beam-before-1.etf`. The verifier rejected `{missing,1,[]}` in `beam-before-1.log`. The new path samples the physical lane at byte accounting, separates off-lane activity and emits real tagged system messages through the VM. A failed helper waits for physical callbacks to settle before removing residual four-tuples matching only the current reference. The isolated C# helper and selected managed erts_internal use the same receive protocol as the pinned mixed helper.

## Evidence and boundaries

The original VM verifies that ram_file_drv is already loaded before using that built-in driver. The local VM uses built-in RAM storage. No external driver library or child command is needed. A process binds to scheduler 1, samples the empty counters, opens RAM data and samples again. It binds to the last scheduler, reads the three payload bytes and samples before and after closing. A separate tracer waits for trace_delivered. The verifier checks the raw open/read payloads, actual scheduler IDs, cumulative byte totals, one new reference per call, unique lane IDs, the corresponding lane breakdown, a running requester and an empty mailbox. Only the order of replies within a single reference may vary.

| Stage | N=1 input/output | N=2 scheduler 1 | N=2 scheduler 2 |
|---|---|---|---|
| Initial | 0/0 | 0/0 | 0/0 |
| Open | 5/8 | 5/8 | 0/0 |
| Read | 13/13 | 5/8 | 8/5 |
| Close | 13/13 | 5/8 | 8/5 |

All four lanes require four replies with N=1 and eight replies with N=2. Permanent HOST cases also check a foreign message, offline and restored normal workers and requester death while a physical callback is delayed. Release passed 90/90, then 92/92 with the registered-port queue tests. The combined IO and port subset passed eight fresh runs at one logical CPU. The source changes cover the existing byte producers. New cross-runtime measurements are specific to the in-VM RAM protocol. External drivers and independent OS command traffic have not been launched or claimed equivalent.
