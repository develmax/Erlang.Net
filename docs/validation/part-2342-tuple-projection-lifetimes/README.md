# Part 2342 — Keeping a checked tuple across calls

Base 13a6ba4cfea9976afc821a6fa137eee48a40ce5e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 7865d388678468b5842ee10ac7d9a4ad973bb7bd0a6c0d33669a4eba015b6846. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2341](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 26.022 |
| [First attempt](initial/first/package/byte-check.json) | 40 | 8 | 0 | 0 | 22.414 |
| [First controls](initial/first/controls/byte-check.json) | 166 | 0 | 0 | 0 | 184.878 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 21.97 |
| [Focused controls](controls/byte-check.json) | 76 | 0 | 0 | 0 | 102.401 |

116 of 124 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1480 to 1482 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). ct_conn_log_h now_to_time/1 projects from Y0 after the call. diameter_capx app_union/1 keeps one root across the fold and drops it after the last read.

[Parent failure](initial/parent-focused.json) and [early pass](initial/first/focused-0.json) show the effect of scheduling. The first implementation handled the pair but ran before final slot renumbering. Inspecting the completed instruction stream confirmed that both trim boundaries are available later. The corrected run covers the two relevant field patterns. The [selected tests](combined-tests.json) passed 40/40. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover nonempty and empty output, invalid tags, competing errors in the inner callback and outer append, and three ways to return a field. [Public execution](native/public/results.json) covers four recv_CEA/3 negotiations and a generated connection log header. The original simulated I/O server [terminated on both images](initial/first/public/results.json) before its format handling was corrected to flatten nested format strings. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
