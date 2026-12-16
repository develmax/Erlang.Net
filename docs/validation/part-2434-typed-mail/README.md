# Part 2434 — Prove integer fields through record updates and receiving loops

Base 316ca6f82328373c12176fec25ea8cb3807e374e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 13eb3dc6f463f556bc8759564cd5e50892de359fb31b491c9aeaf0178b36bc17. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 17.008 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 16.886 |
| [Focused controls](controls/byte-check.json) | 1 | 0 | 0 | 0 | 3.767 |

48 of 49 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects mailbox scan, record update, send and trim. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1644 to 1645 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). main_loop/2 now matches in the normalized comparison.

Extend the existing record proof on demand to follow a field through initializers, aliases and recursively forwarded updates. Preserve the fallback message while comparing the projected field. Split the terminal paths before decrementing a proven integer and constructing the changed record.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. An initial preview failed with CS0111 due to an existing method name. Rename the new method for record counters. The parent left the state in a larger frame and missed the trim on the update edge.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Check ignored messages, relay and reply order, negative counts, parent, watched and timeout exits. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
