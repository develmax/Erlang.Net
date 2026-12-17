# Part 2327 — Ordered list rows with a boolean partition

Base 49ce7a9ac8d1d411107290a16d2cb8b6eea473f0. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9643fb4e6d0d5545a3634c0e7911c2c1410ba5d97862af49784b73ee2608bb16. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 22.903 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 21.71 |
| [Controls](controls/byte-check.json) | 113 | 0 | 0 | 0 | 31.678 |

Direct byte checks confirm 151 of 161 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with list extraction and selection with either arithmetic or tuple construction. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1453 to 1454 of 1649. megaco_binary_term_id_gen gained encode_id_level1/5. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on the unpartitioned scan. [Selected tests](combined-tests.json) passed 36/36. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The bit_rows fixture covers different keys, both modes, empty and full boundaries, an improper selection, invalid arithmetic and function_clause. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
