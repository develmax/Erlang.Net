# Part 2258 — Frame placement on lookup branches

Base 1b22a52d31aa986e7c2c562e61839035d5754e9d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d18784a59cc7e19408806160afc5ee85b3400434cd2f6c7f3595a0674a1902ba. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 22.129 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 24.169 |
| [Controls](controls/byte-check.json) | 250 | 0 | 0 | 0 | 51.651 |

Direct byte checks confirm 281 of 298 files. No gains or losses. The final controls cover get/1. [First build](initial/first/controls/byte-check.json) tested 293 controls using get/1 or get_map_elements in disassemblies up to 180000 bytes and 48 candidates separately. It passed 405 tests, but lost reltool_fgraph:is_defined/2 by writing X2 after the last read of X0. A [new failing check](initial/early-focused.json) reproduced this. The allocator now keeps only operands referenced in the match or either arm. The affected controls include reltool_fgraph. One candidate worker and two control workers recompiled every selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 on its own build.

[Normalized functions](delta.json) rose from 1315 to 1318 of 1649. diameter_dist gained dispatch/1, pattern/0, search/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover all 48 candidates. [Search leads](next-edges.json) combine parent disassembly and the older Part 2159 census for 515 other paths. These overlapping groups of instructions are candidates for analysis only.

The [parent test](initial/parent-focused.json) detected allocation before a lookup test and extra copies. [Selected tests](combined-tests.json) passed 46/46. Layout, source plans, admission and readiness passed. Admission rejected an [existing path](initial/first/output-conflict.log) and completed with a fresh directory.

[Paired ERTS checks](native/package-native.json) exercise dictionary hits and misses, saved keys, a bound match, map defaults, improper lists, integer limits and diameter_dist hashing with absent and populated local ETS. All eight fixture functions match after source directory normalization. [Exports](native/smoke.json) match. Complete regression and uncached release acceptance remain pending.
