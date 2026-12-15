# Part 2328 — Retained triple fields across list concatenation

Base 03046ef8b6c413bcfc2f485c39d0c20380548643. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 84d49ababa6e8772761b2d8a8fd7ddefb3789131f7cc54e6a79671f823cb01d6. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 21.71 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 21.599 |
| [Controls](controls/byte-check.json) | 146 | 0 | 0 | 0 | 33.05 |

Direct byte checks confirm 184 of 194 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with list extraction with tuple dispatch or list concatenation. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1454 to 1455 of 1649. megaco_binary_term_id_gen gained decode_ids1/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on extra tuple and list projections. [Selected tests](combined-tests.json) passed 54/54. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The append_rows fixture covers a terminal row, recursive accumulation, an empty list, an invalid head, a nonempty singleton tail and a non-list. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
