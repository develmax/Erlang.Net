# Part 2322 — Measured arguments and checked masks

Base fe0ed817d8d8ce12722c9976066d8eeced70cdf4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 2e1226cbfd9a99c4008fa6af774222629ce9b620f17bcf02f0bd8c31a455d1b8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 22.002 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 20.444 |
| [Controls](controls/byte-check.json) | 30 | 0 | 0 | 0 | 17.636 |

Direct byte checks confirm 68 of 78 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with length and list tests or bit masks in tuple-producing calls. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1446 to 1448 of 1649. megaco_binary_term_id_gen gained decode_ids/3, decode_wildcard/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on eager frame placement before the first checked mask. The [initial build](initial/failed-compile.log) exposed CS1061. Reuse the existing SourceModule property for the original syntax. [Selected tests](combined-tests.json) passed 31/31. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The index_fields fixture covers list and numeric configuration, empty and non-empty results, bad input length, a non-integer and a wrong list size. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
