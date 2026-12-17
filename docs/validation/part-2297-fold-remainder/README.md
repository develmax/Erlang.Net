# Part 2297 — Projected list accumulators and checked mapfold results

Base 4feb56c959ee3ea945aad82a53ca94bf1a803b87. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ade4c5169e30c9c78349dd14eb7590b1f86bbb76b47793d1f906c4255cd0e0e9. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 23.232 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 22.055 |
| [Controls](controls/byte-check.json) | 30 | 0 | 0 | 0 | 97.455 |

Direct byte checks confirm 65 of 78 files. No complete file gained or lost. Controls contain mapfold or maps:from_list in earlier disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850 separately.

[Normalized functions](delta.json) rose from 1395 to 1396 of 1649. sys_core_alias gained put_pattern_keys/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on mapfold tuple handling and a projected input list. [Selected tests](combined-tests.json) passed 21/21. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise Core pattern aliases, empty modules, list input from a recursive producer, exported unknown input, bad maps:from_list arguments, empty lists and retained map_size values on badmatch. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
