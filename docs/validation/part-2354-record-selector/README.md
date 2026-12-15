# Part 2354 — Dispatch on one checked record column

Base a518eab75fb5f2b791a64bd977785eefe0b6ecab. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e31cb9bd67353692fddecf5d3d0c2ff4ea7d5dad8f955547d28f49245b8c46c7. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2353](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 26.622 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 26.672 |
| [Focused controls](controls/byte-check.json) | 104 | 0 | 0 | 0 | 184.116 |

144 of 152 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1500 to 1502 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ct_conn_log_h actionstr/1 now selects on one field and shares the two identical arrow strings. get_fd/2 replaces a dead carrier with the selected key and keeps only the options list across the call. No previously matching function was lost. The synthetic record_selector functions match after excluding line instructions. See the independent [assembly](native/fixture-reference/record_selector.S) and [direct output](native/package/record_selector.gen).

The [parent failure](initial/parent-focused.json) reproduces repeated record checks and a redundant key register. Exported functions keep the tag check, including failure on malformed tuples. The [selected tests](combined-tests.json) passed 43/43. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover duplicate literal results, fallback keys, missing and malformed records. The [initial probe](initial/parent-public/results.json) waited for output on an empty send. Both images timed out because OTP deliberately suppresses it. The [corrected probe](native/public/results.json) checks silence before a barrier and eight headers with nonempty data formatted through ct_telnet. The in-memory group leader flattens the nested format before formatting, as in Part 2349. The lookup branch is checked by a synthetic equivalent. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
