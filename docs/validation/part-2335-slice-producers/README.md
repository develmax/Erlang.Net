# Part 2335 — Recursive slice producers

Base 58288fbbaa0a0393321a365bb3ad421b1eeba087. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 7d4fd1476f91619a22d59f358e8fb665279d11c8a0433efd6ee50c2ff0d2fec4. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 39 | 9 | 0 | 0 | 21.463 |
| [Candidates](package/byte-check.json) | 39 | 9 | 0 | 0 | 21.764 |
| [Controls](controls/byte-check.json) | 22 | 0 | 0 | 0 | 23.072 |

61 of 70 whole files agree. No file gains or losses. Controls selected from small prior disassemblies using binary:part or trimmed list construction with callbacks or byte_size. One candidate worker and two control workers. [Part 2330](../part-2330-protected-zip-loops/README.md) measured 841/850 separately.

[Normalized functions](delta.json) increased from 1471 to 1473 of 1649. binary moved from 41 to 43 of 46. See [first mismatches](differences.tsv) and [groups](groups.json).

[Parent failure](initial/parent-focused.json) demonstrates a missing trim across the recursive call. The [first build](initial/first/package/differences.tsv) retained is_nil for a private list seeded by lists:sort/1. It passed 73 selected tests, with 39/48 candidates and 22/22 controls. The revised proof uses the existing proper-list generator classifier and leaves the test for public inputs. The [selected tests](combined-tests.json) passed 11/11, including an open position parameter control. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover empty slices, repeated positions, tuple carrying, callback errors, invalid positions and malformed lists. [Extended checks](native/wide/results.json) exercise both hex cases at lengths 0, 1, 7, 8, 9 and 256, every byte, invalid characters, partial bits, bin_to_list, join, insertion positions, replacement callbacks and exception metadata. [Exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
