# Part 2343 — Message effects in list generators

Base d1931cc2fc12eaffda9b4e99a5400b104bcd7c1e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f7371336cf5068e3a44a61eefef6c9f8b55b431716d5055d0df85c81a4f31b73. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2342](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 21.97 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 24.516 |
| [Focused controls](controls/byte-check.json) | 51 | 0 | 0 | 0 | 15.941 |

91 of 99 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1482 to 1483 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). The application_master termination loop now has a separate recursive helper for its generator. All 26 lines of the normalized helper match. The parent still uses a different source register and copy order. The synthetic helpers differ on the source path because erlc used a relative path and the test passed a bare filename.

The [parent failure](initial/parent-focused.json) covers a collected result, a discarded expression and an explicit wildcard assignment. The [selected tests](combined-tests.json) passed 25/25. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover send order, skipped rows, an improper generator tail and invalid destinations. [Public execution](native/public/results.json) covers get_child/1, stop/1 and a dead peer with an isolated message responder. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
