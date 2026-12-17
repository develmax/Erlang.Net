# Part 2352 — Keep projected values across calls in closures and generators

Base 8ebd95e5b3af8cbba1bebd9155fe4dce25748b46. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 dffe450e3059354f8ee3dc1854527056e138ce529b0cb076fe2782d0035ffe2f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2351](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 27.396 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 27.916 |
| [Focused controls](controls/byte-check.json) | 87 | 0 | 0 | 0 | 165.95 |

127 of 135 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1497 to 1499 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). The two gains in logger_simple_h are the display/1 generator and display_report/1 pair callback. No previously matching function was lost. The changed display_report/2 still differs on frame size and arithmetic. Its [typed reports](native/typed/results.json) matched for atom and non-atom report types. All synthetic function bodies agree after excluding line instructions. See the independent [assembly](native/fixture-reference/live_cells.S) and [direct output](native/package/live_cells.gen).

The [parent failure](initial/parent-focused.json) reproduces reversed head and tail placement and eager tuple projection. Part 2351 reran the earlier 121 controls because the predicate substitution missed Erlang's module qualifier. This run selects both list retries and cross-call projection users afresh and includes stream calls. The [initial build](initial/failed-compile.log) hit CS0119 because the emitter method Pattern shadowed the syntax type. The explicit Erlang.Pattern.Tuple name removes that ambiguity. The [selected tests](combined-tests.json) passed 56/56. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover simultaneous uses and early consumption of cell components. The [logging probe](native/public/results.json) exercises log/2 with format arguments, key and value pairs, mixed reports, text and invalid messages. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
