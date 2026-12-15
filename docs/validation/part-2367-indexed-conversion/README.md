# Part 2367 — Indexed folds with protected binary conversion

Base 0f1eca320ae7c0235d4fcaefd8ff2e69841e5dcd. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 b4ff241683e2e7bbe30b8f19875b8a8a8f6a95a800bad8cf0fbbfec216a09c91. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2366](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 23.537 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 28.535 |
| [Focused controls](controls/byte-check.json) | 4 | 0 | 0 | 0 | 5.284 |

44 of 52 whole files agree. No file gains or losses within this scope. Controls use try_case, put_tuple2, call_last and either binary construction or list deconstruction. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1524 to 1526 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ram_file, pwrite_1/4 and pwrite_2/3 match. No earlier matches were lost. The indexed_packets fixture uses distinct nonzero seeds and increments by two. The synthetic collector matches after location normalization. Its consumer still differs on singleton reason substitution and the binary pattern helper uses a different match schedule. See the independent [assembly](native/fixture-reference/indexed_packets.S) and [direct output](native/package/indexed_packets.gen).

The [parent failure](initial/parent-focused.json) checks six live frame slots on the conversion path, separate binary constructors and elimination of the proved arity check. The [selected tests](combined-tests.json) passed 16/16. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise list order, first failure, conversion exceptions, offset limits, improper lists and the exact unmatched case value. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) open a RAM file, write binaries and nested lists, read back overlapping ranges and verify that a later out-of-bounds input prevents earlier writes. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
