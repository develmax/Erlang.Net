# Part 2334 — Closed writable binary folds

Base bc1e178dda7bc7fbc2c10a64dee9e24fd520b63f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 704e72e00dc53e6e7009cb70b8d7a7c91dee4ef2fca95d963369ce4acd8215d6. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 39 | 9 | 0 | 0 | 31.642 |
| [Candidates](package/byte-check.json) | 39 | 9 | 0 | 0 | 21.463 |
| [Controls](controls/byte-check.json) | 6 | 0 | 0 | 0 | 23.141 |

45 of 54 whole files agree. No file gains or losses. Controls selected from small prior disassemblies using binary construction with an append, exception handler or list extraction. One candidate worker and two control workers. [Part 2330](../part-2330-protected-zip-loops/README.md) measured 841/850 separately.

[Normalized functions](delta.json) increased from 1469 to 1471 of 1649. binary moved from 39 to 41 of 46. See [first mismatches](differences.tsv) and [groups](groups.json).

[Parent failure](initial/parent-focused.json) demonstrates missing writable initialization. The [selected tests](combined-tests.json) passed 86/86, including an exported worker control. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover empty, singleton, multi-element and improper lists, invalid separators, an externally supplied accumulator and error stack arguments. [Extended checks](native/wide/results.json) exercise both hex cases at lengths 0, 1, 7, 8, 9 and 256, every byte, invalid characters, partial bits, join, bin_to_list, replace and exception metadata. [Exports](native/smoke.json) matched. Removed 40 hash-verified copies of five build dependencies from completed local output directories (291313216 bytes). Identical originals remain in part-2325. [Inventory](duplicate-dependencies.json). Final regression and uncached acceptance remain pending.
