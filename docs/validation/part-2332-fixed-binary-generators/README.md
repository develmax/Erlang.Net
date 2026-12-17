# Part 2332 — Writable block generators and resumed binary tails

Base 3fa4055bad5cb4d186f6637c18cd74afd218d1a8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f689a91c92cd4be7bafd74547207437dbdee8c00760ae586e5b145d7b58aa3a0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 39 | 9 | 0 | 0 | 21.688 |
| [Candidates](package/byte-check.json) | 39 | 9 | 0 | 0 | 25.995 |
| [Controls](controls/byte-check.json) | 8 | 0 | 0 | 0 | 8.44 |

47 of 56 whole files agree. No file gains or losses. Controls selected from small prior disassemblies using writable initialization or binary construction with private append or match. One candidate worker and two control workers. [Part 2330](../part-2330-protected-zip-loops/README.md) measured 841/850 separately.

[Normalized functions](delta.json) increased from 1458 to 1464 of 1649. binary moved from 28 to 34 of 46. See [first mismatches](differences.tsv) and [groups](groups.json).

[Parent failure](initial/parent-focused.json) demonstrates missing lifted loops. The [selected tests](combined-tests.json) passed 85/85, including an exported accumulator control. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover empty, complete and partial blocks with and without a captured offset, lookup errors and an external accumulator. [Extended checks](native/wide/results.json) exercise both hex cases at lengths 0, 1, 7, 8, 9 and 256, every byte, invalid characters and partial bits. [Exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
