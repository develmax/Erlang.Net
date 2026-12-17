# Part 2406 — Separate cons and binary match failures before recursive splicing

Base 67013db378b220bdc111e2a197b91fee92e520aa. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 45206499d100ebfd387d389a9c83237814224231728427c2d4980e30f2680eee. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 44 | 4 | 0 | 0 | 18.16 |
| [Candidates](package/byte-check.json) | 44 | 4 | 0 | 0 | 17.861 |
| [Focused controls](controls/byte-check.json) | 34 | 0 | 0 | 0 | 136.067 |

78 of 82 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects binary matching with cons construction and a local tail call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1597 to 1598 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). is_path/1 now agrees.

Retain the outer tail in X0 and split the bitstring failure edges. A failed match start can still enter a cons row. Width failure skips that row. Reuse literal guard alternatives and keep the nil check for unknown inputs.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 23/23 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent preserved the list tail and both head projections on the stack across branches that only tail call.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks nested lists, improper inner tails, binary and unaligned bitstrings, numeric equality and empty cells. Public calls exercise parsing and flattening with and without inheritance. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
