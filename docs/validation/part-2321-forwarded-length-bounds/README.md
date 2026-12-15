# Part 2321 — Forwarded numeric and length bounds

Base cfe5b708bd5e33650afe845891efd91df134f4e4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 403beea3657e087992d35b216d73c54364b54d8817f815e69a4a6e8865cefe7c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 22.222 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 22.002 |
| [Controls](controls/byte-check.json) | 56 | 0 | 0 | 0 | 20.794 |

Direct byte checks confirm 94 of 104 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with exact tests, ordering and garbage-collecting BIF calls. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1444 to 1446 of 1649. megaco_binary_term_id_gen gained encode_all/3, encode_choose/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on a length-based guarded offset. [Selected tests](combined-tests.json) passed 24/24. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The level_value fixture covers positive, zero and negative offsets, non-empty lengths, and rejection of floating zero by an integer pattern. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
