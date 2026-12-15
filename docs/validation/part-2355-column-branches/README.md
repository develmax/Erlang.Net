# Part 2355 — Ordered two-column branches

Base 030678c6995ba1bcf64d4cae49729b573c2b537e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 70c8bca8868bbe9fed418d9ab60d4391b46c5cdeb50fa9dc6d6d74a3bae5ea5d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2354](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 26.672 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 29.052 |
| [Focused controls](controls/byte-check.json) | 104 | 0 | 0 | 0 | 264.92 |

144 of 152 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1502 to 1503 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ct_conn_log_h, serverstr/1 matches. The only remaining difference in format_head/5 is the atom type annotation on X2. The new decision tree shares the outer atom test and uses an inner failure continuation. No previously matching function was lost. The synthetic column_cases example matches on route, show and show_inner excluding line instructions. Its open fallback retains different projections. See the independent [assembly](native/fixture-reference/column_cases.S) and [direct output](native/package/column_cases.gen).

The [parent failure](initial/parent-focused.json) reproduces repeated tests, projections and a redundant spill. Exported functions keep the tag check, including failure on malformed tuples. The [selected tests](combined-tests.json) passed 69/69. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover both dimensions, wrong tags, unexpected input and all three call sequences. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) also check empty-send suppression and eight headers on the release module. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
