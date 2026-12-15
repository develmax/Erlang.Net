# Part 2365 — Integer dispatch and list prefix lifetimes

Base e8fb96dbc3d9f8c742326a819ac0835d15d09203. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c2db28ee6b93fee95daf71a357848bae0c6534e5fb444129de22f575f1d92368. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2364](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 27.354 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 29.074 |
| [Focused controls](controls/byte-check.json) | 17 | 0 | 0 | 0 | 205.036 |

57 of 65 whole files agree. No file gains or losses within this scope. The selector requires an integer select table, two or more list reads, allocation, local call and tuple construction. One candidate worker and one control worker. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1521 to 1522 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ram_file, translate_response/2 matches. No earlier matches were lost. The prefix_columns fixture covers a different prefix length with a copy cycle and both proper and improper input lists. See the independent [assembly](native/fixture-reference/prefix_columns.S) and [direct output](native/package/prefix_columns.gen).

The [parent failure](initial/parent-focused.json) checks grouped keys, a retained suffix, stack sizes and the swap. The [selected tests](combined-tests.json) passed 28/28. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise short and long lists, a live improper suffix, unequal numeric types and a conversion error. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) open a RAM file, exercise advice and allocation, reject out-of-range positions and lengths, write and read binary data, check EOF and retrieve the contents. Both probes also check list-mode payloads, a numeric file size and an invalid position. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.

## Archived dependencies

On D, 88 archived copies of the same two Roslyn DLLs in 44 completed build outputs now use NTFS hard links. Source and destination hashes were checked before replacement and verified again after linking. No compiler assemblies or evidence files were replaced. See the [manifest](archived-roslyn.json) and [volume readings](archived-space.json). The linked DLLs account for 1209285792 duplicate bytes. Free space rose from 228950016 to 1438425088 bytes during the operation.
