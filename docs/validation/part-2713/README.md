# Part 2713 — Heap diagnostics, hibernation and paired library contracts

Windows x64, OTP 29.2.1, SDK 10.0.405 and .NET 10.0.11. [Build hashes](hashes.json) include the runtime used for both test and audit runs. The [coverage matrix](coverage.csv) joins the 745 default entries and 1,683 selectable signatures by module, function and arity. A blank direct report means outside the default ledger. A zero in the paired column means no comparison here.

## P0

Explicit process_info/2 now returns the ordered eleven-field garbage_collection_info list. Duplicate keys and memory totals use one generation snapshot. Heap warnings carry that layout. The test checks 336 binary fields and 168 minor counts against the [OTP trace](../part-2712/otp.txt). Local slabs are shared between generations. Occupied old words are attributed to old space and remaining capacity to young space. This is not identical to ERTS block allocation, stack layout or pre-sweep reporting.

The [initial failure](overflow.txt) occurred when a spawned external fun entered the original erlang:hibernate/0 fallback. Its static self-call now waits on the mailbox without consuming the wake message. The paired audit checks a queued wake and 140 child policy observations across spawn_opt and spawn_request arities 2 through 5 on each route. It compares rejected options, asynchronous replies and five returned policy fields. Remote nodes, all races and full hibernation memory effects remain open.

## P1

[Initial comparisons](initial.json) exposed missing dependencies in five modules. Both routes now load gen and erl_posix_msg where needed. The code fixture starts the original init, loader and code_server in interactive mode with an empty library directory. Explicit bootstrap primitives are installed before the internal library fills unbound entries. No replacement code server or expected response is injected.

[Final results](paired.json) cover 698 signatures and 4,373 observations per backend. The 985 unprobed signatures and untested partitions of sampled signatures remain open. All 24 known differences and 541 pending entries retain their status. Paired cases cover 12 of those 24 and 223 of those 541. For self/0 the result must equal the calling PID in each VM. The new process_info/1 and statistics/1 cases exercise invalid inputs only. Direct tests cover all 745 entries and are not proof of whole-contract parity.

## Direct failures

Of the 745 direct cases, 732 passed and 13 port cases failed. The initial mfa4-current.json run missed the Debug halt helper. The [rerun](halt.json) used the matching Release Erlang.HaltProbe from the test output staged at the hardcoded Debug path after the standalone Debug build failed. The [port rerun](ports.json) after building Erlang.PortProbe retained all 13 failures. The independent [pipe probe](pipe.py) reproduced [Win32 error 5](pipe.json) opening the write end of a newly created pipe in this execution environment. The runtime maps this setup failure to einval. Rerun these cases on an unrestricted Windows worker before granting acceptance. Raw failures remain in the first reports. The matrix uses the latest observation for each case.

## Replay

Run the pinned escript on tools/Validation/Erlang.OtpUpdateAudit/contracts.escript with a fresh output directory. Alternatively use the archived cases.etf and contracts.json directly. From the repository root run the Release Erlang.OtpUpdateAudit.dll with `--contracts . docs/validation/part-2713 OUTPUT.json`. Replay each *-current.json ExactCases list with repeated --case flags on the Release Erlang.Tests.dll. The 13 groups cover 1795 distinct tests of 10,746. Of these, 1782 passed and 13 failed after reruns. Build both subprocess helpers in their default Debug output locations first. [Raw evidence bindings](pins.json) passed. Readiness still uses the historical Part 2649 full input.
