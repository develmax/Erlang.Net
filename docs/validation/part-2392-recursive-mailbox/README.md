# Part 2392 — Place recursive receive frames after terminal tests and trim per path

Base 144803345c630e2d68bde3cb0403928ef9296ed2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f5a0c76a8c5819dbb7c00e2163b8aeed25c57685077df31d31b6c052b73949d9. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 42 | 6 | 0 | 0 | 17.723 |
| [Candidates](package/byte-check.json) | 43 | 5 | 0 | 0 | 18.277 |
| [Focused controls](controls/byte-check.json) | 29 | 0 | 0 | 0 | 41.974 |

72 of 77 whole files agree. Gained erts_code_purger.beam. No losses. The [control filter](controls.eval.txt) selects a receive loop with tuple arity dispatch or trim and a local tail call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1574 to 1575 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). cpc_receive/4 now agrees. All 29 normalized functions in erts_code_purger match.

Follow record and pair inputs through local call cycles. Put the terminal cursor checks before the receive frame. Reserve stack slots for common projections across the scan, then assign the remaining values according to the updated and unchanged paths. Preserve the guard failure path and remove each message exactly once.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 54/54 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent repeated tuple tests at entry and kept the shared frame on recursive paths. The [initial build](initial/failed-compile.log) found a duplicate nested record name. The mailbox planner now uses its own type.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks deferral, a wrong ticket, a side effect, a state update, both terminal modes and rejection. Public calls cover a missing module, invalid arguments and a pending lambda. No active code was purged. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
