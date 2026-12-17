# Part 2436 — Trim protected callback replies according to surviving projections

Base 35816dedb4c87fe746b56665e6447e9defbca5c5. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c8fea7e571a740d913a02bc91e4a2af262246e572028c1665b32f8d4a1210e2a. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 17.512 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 16.807 |
| [Focused controls](controls/byte-check.json) | 19 | 0 | 0 | 0 | 10.919 |

66 of 67 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects trim with apply, badmatch and value selection or with send and a framed tail. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1646 to 1647 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). start_it_old/4 now matches in the normalized comparison.

Use a previous record check only on direct continuations of the checked case. Save the full reply across the notification only when its final field is needed. Compact the frames from their distinct live sets.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. An initial preview sorted two outgoing loads by compacted slots. Recover the original order across the discarded send and both trims before ranking the loads. The parent missed four trims and checked a proven record again.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Check both successes, a caught exit, an explicit error, an unexpected reply and a failed input pair match. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
