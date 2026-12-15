# Part 2364 — Selective receive with bound senders and shared handlers

Base 7a7ca25417f3bb16f768b32504488c28cd7014d5. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 67f9ca397dd1c7b4ed4c451c01813a7482d01aa590f264cfec047b096fd7b7ed. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2363](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 26.391 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 27.354 |
| [Focused controls](controls/byte-check.json) | 22 | 0 | 0 | 0 | 55.92 |

62 of 70 whole files agree. No file gains or losses within this scope. The selector uses receive scans, message removal and nearby arity dispatch, exception handling or list reads. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1519 to 1521 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ram_file, get_response/1 and ll_close/1 match. No earlier matches were lost. The mailbox_paths fixture covers a bound port, an unconstrained sender, a rejected empty payload and a zero timeout after a protected call. See the independent [assembly](native/fixture-reference/mailbox_paths.S) and [direct output](native/package/mailbox_paths.gen).

The synthetic watch/1 still emits a redundant comparison with undefined after the port check. The matched receive and cleanup bodies agree with the reference.

The [parent failure](initial/parent-focused.json) checks the frame size, scan join, message removal and timeout. The [first probe](initial/initial-probe/baseline-native.json) assumed erlang:ports/0 was nonempty. Both images failed with badmatch on []. The corrected fixture opens and closes its own RAM file port. The [selected tests](combined-tests.json) passed 22/22. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise matching senders, skipped messages, a protected effect on success and error, and timeout. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) open a RAM file, exercise advice and allocation, reject out-of-range positions and lengths, write and read binary data, check EOF and retrieve the contents. Both probes also verify that unrelated data and exit messages remain queued after I/O. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
