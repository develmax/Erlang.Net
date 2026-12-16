# Part 2440 — Reuse fixed width results through identity tuple reconstruction

Base e416f33d8d82d20f563662a89d78f2dcde31fd35. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 7074d27a8fd3249b11f44f0348fca1174fc2842ef7ff45f38d2e2485619b54df. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 16.632 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 17.177 |
| [Focused controls](controls/byte-check.json) | 5 | 0 | 0 | 0 | 8.368 |

5 of 29 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects short list traversals with a local binary call, an X0 cons head, a retained tail and a framed call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 380 to 381 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). handle_headers/2 now matches in the normalized comparison.

Require fresh variables, the exact original field order, no additional reads and a proven tuple width on every successful local return. Preserve the producer and its evaluation order. Decline calls with unknown result shapes.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent projected both fields and allocated a second tuple and two extra frame slots.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Check a list of returned pairs, reordered fields, a bound pattern and an unknown return with a badmatch. Exercise the header producer on values with whitespace and extra separators and on a malformed input. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
