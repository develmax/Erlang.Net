# Part 2336 — Signed slices and tuple option folds

Base ed1064025175912edc7849d69594998ed19a980e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c42f92c05e01d1effa71e8a79305ff00171f277a718154c597f02902db9dd0db. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 39 | 9 | 0 | 0 | 21.764 |
| [Candidates](package/byte-check.json) | 39 | 9 | 0 | 0 | 25.813 |
| [Controls](controls/byte-check.json) | 162 | 0 | 0 | 0 | 74.919 |

201 of 210 whole files agree. No file gains or losses. Controls selected from small prior disassemblies using exception propagation, bounded byte sizes or tagged list and tuple construction. One candidate worker and two control workers. [Part 2330](../part-2330-protected-zip-loops/README.md) measured 841/850 separately.

[Normalized functions](delta.json) increased from 1473 to 1475 of 1649. binary moved from 43 to 45 of 46. See [first mismatches](differences.tsv) and [groups](groups.json).

[Parent failure](initial/parent-focused.json) demonstrates missing shared propagation and reason swaps. [First attempt](initial/first/focused-0.log) passed 67 of 68 selected tests. The option fixture failed to compile because an auto-imported throw/1 reached the local entry table. Resolve the BIF explicitly when the stack cannot be discarded. Whole files were 39/48 and 162/162. The [selected tests](combined-tests.json) passed 41/41, including an exported tuple state control. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover zero, negative and positive lengths, invalid input types and ranges, tuple option updates, malformed tags and improper lists. [Extended checks](native/wide/results.json) exercise both hex cases at lengths 0, 1, 7, 8, 9 and 256, every byte, invalid characters, partial bits, bin_to_list, join, insertion positions, replacement callbacks and exception metadata. [Exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
