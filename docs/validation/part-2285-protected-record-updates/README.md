# Part 2285 — Protected callback lifetimes and record updates

Base c51b8032af56925d9c6bd1d4037614845b1edc72. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1e9a71d77e99dc59088857766952dc433ee81c0e619eeeb1a2afc127060de51a. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 33 | 15 | 0 | 0 | 27.004 |
| [Candidates](package/byte-check.json) | 33 | 15 | 0 | 0 | 25.347 |
| [Controls](controls/byte-check.json) | 190 | 0 | 0 | 0 | 47.125 |

Direct byte checks confirm 223 of 238 files. No complete file gained or lost. Controls contain try_case or update_record in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2278](../part-2278-tagged-effects/README.md) measured 835/850 separately.

[Normalized functions](delta.json) rose from 1368 to 1369 of 1649. ct_gen_conn gained init/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on early saved fields and excess spills. Changing is_pid to is_atom must not retain the PID test. [Selected tests](combined-tests.json) passed 131/131. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise record initialization, guarded PID success, missing records, rejected and exceptional replies, error propagation and try_clause, callbacks, missing processes and timeouts. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
