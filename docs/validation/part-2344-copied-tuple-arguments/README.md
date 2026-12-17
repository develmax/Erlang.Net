# Part 2344 — Tuple input copies at call boundaries

Base dd24ad720920e61dcf84a7c65c59617885b3b407. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e2cbad55b63c3bd7bc28744af5ba1813735b51b3100230bc8338e7645768bbc7. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2343](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 24.516 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 33.447 |
| [Focused controls](controls/byte-check.json) | 40 | 0 | 0 | 0 | 247.057 |

80 of 88 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1483 to 1484 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). application_master terminate/2 now uses the incoming tuple for its first projection and a stack root for later projections. All 26 lines of the normalized helper match. The parent still uses a different source register and copy order. The synthetic helpers differ on the source path because erlc used a relative path and the test passed a bare filename.

The [parent failure](initial/parent-focused.json) shows stale stack source preference and reversed argument order. The [selected tests](combined-tests.json) passed 24/24. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover continuation effects, bad input, invalid generator tails and the final exit. [Public execution](native/public/results.json) covers start and stop of a temporary application with a local callback, get_child/1, stop/1 and a dead peer. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
