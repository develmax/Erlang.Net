# Part 2320 — Measured list offsets and delayed exit frames

Base cf904f0074d32b2c5cf748039a1a9d0ec0b407dc. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 90d8e0882cafa20d1150f19731e46b969dd7c74da1b3bdabc80065c46bb4dc78. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 21.334 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 22.222 |
| [Controls](controls/byte-check.json) | 72 | 0 | 0 | 0 | 24.596 |

Direct byte checks confirm 110 of 120 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with list decomposition with length or heap-checked arithmetic and cons construction. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1440 to 1444 of 1649. megaco_binary_term_id_gen gained decode_ids2/5, decode_ids3/5, decode_ids4/3, encode_ids1/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on early list allocations. [First pass](initial/first/package/delta.json) matched the head shift but [failed the list scan regression](initial/first/focused-0.json). BeamComparisonControlFlow already lowers the exhaustive comparison case to an if. The scan and its consumer now read the lowered guard. [Selected tests](combined-tests.json) passed 32/32. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The list_offsets fixture covers strict and inclusive boundaries, improper tails, shift errors and invalid lengths. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
