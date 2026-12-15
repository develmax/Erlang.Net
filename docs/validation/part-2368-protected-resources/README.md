# Part 2368 — Resource lifetimes and shared exception continuations

Base d9056b3231fcc1a7b2586df8667b03a75bea4eb2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f1a74c48cc52edf29b22e43c89869860b7fcd97c4dd8873b2714fe23150cfc99. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2367](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 28.535 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 30.252 |
| [Focused controls](controls/byte-check.json) | 32 | 0 | 0 | 0 | 55.122 |

73 of 80 whole files agree. Gained ram_file.beam, with no losses. [All sections and file digests](chunks.json) agree. Controls use try_case, put_tuple2, call and either try_case_end or trim. One candidate worker and one control worker. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1526 to 1529 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ram_file, open/2, ll_open/3 and call_port/2 match. No earlier matches were lost. The resource_paths fixture still differs on local callees and atom result specialization. It has a distinct flag mask, a dynamic resource and an unproven command entry. See the independent [assembly](native/fixture-reference/resource_paths.S) and [direct output](native/package/resource_paths.gen).

The [parent failure](initial/parent-focused.json) checks protected frame sizes, arity elimination, both handlers and the cleanup trim. Rerunning the initial fixture diagnostic with a nonconstant result hit exclusive output creation. Preserved the [error](initial/first-diagnosis/fx-diagnose.log) and the earlier results separately, then regenerated the diagnostic in an empty destination. The first build passed the original 47 tests and gained two normalized functions. Its [file diagnostics](initial/first/chunks.json) exposed a missing binary unit and a missing input union across a nested retry. The [extended test](initial/first/untyped-focused.json) failed on this build. Retain byte alignment for checked binary inputs and follow dominating matches across calls within the same Erlang scope. The historical fixture runner also initially lacked Erlang.Terms.dll in the isolated first-build folder. Linked the matching dependencies and repeated this diagnostic. The [selected tests](combined-tests.json) passed 47/47. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise cleanup, unmatched results, catch ordering and rethrow. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) cover a malformed initial value, a dead port and invalid iodata alongside reads, writes, positions and notification ordering. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
