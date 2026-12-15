# Part 2298 — Shared record lookups and dictionary value lifetimes

Base 73fc537873dd2a62657039904dcbfda875bdd6c2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 58b4b458769e2c09bcd6b3d43735b39120395b609d4238b6f7251ab36ad18b7f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 22.055 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 20.681 |
| [Controls](controls/byte-check.json) | 23 | 0 | 0 | 0 | 9.146 |

Direct byte checks confirm 58 of 71 files. No complete file gained or lost. Controls contain record updates with map operations or integer and atom conversions in earlier disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850 separately.

[Normalized functions](delta.json) rose from 1396 to 1398 of 1649. sys_core_alias gained new_var_name/2, sub_cache_nodes/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on redundant key checks and record frame size. [Selected tests](combined-tests.json) passed 21/21. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise Core pattern aliases, empty modules, cache hits, absent keys, invalid maps, clause failure, conversion failures and counter effects before map writes. [Exports](native/smoke.json) match. One instruction difference remains in the synthetic create/2 fixture. The record forwarded through a lookup retains reuse instead of inplace. Preserve this for the next ownership proof. Complete regression and release acceptance pending.
