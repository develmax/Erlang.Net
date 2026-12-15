# Part 2356 — Guarded field types and dynamic tail moves

Base cf060062b6ecdc21434040087fb0586fb108eaa1. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 8c5284e13613e7a59ba95240692a1d9a743fd93ba808398663bc63f9f92fc9c8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2355](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 29.052 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 27.106 |
| [Focused controls](controls/byte-check.json) | 8 | 0 | 0 | 0 | 10.12 |

48 of 56 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1503 to 1505 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ct_conn_log_h, format_head/5 and format_data/3 match. No previously matching function was lost. The guarded_forward fixture separates an all-atom join from one with an integer alternative. Its send and choose entry functions still differ. See the independent [assembly](native/fixture-reference/guarded_forward.S) and [direct output](native/package/guarded_forward.gen).

The [initial build](initial/failed-compile.log) failed with CS7036. The guarded analysis now explicitly disables list result tracking. The [parent failure](initial/parent-focused.json) reproduces missing type annotations and a redundant spill. The emitter keeps an unrestricted input for mixed incoming values. The [selected tests](combined-tests.json) passed 36/36. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover alternative guards, record updates, mixed input values, empty list and binary, nonempty payloads and an invalid module. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) also check empty-send suppression and eight headers on the release module. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
