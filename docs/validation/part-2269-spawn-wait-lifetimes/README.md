# Part 2269 — Closure capture and spawned PID lifetimes

Base a7a7b16fe1d95225263d4b85dd4306c1eab64e79. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 345807a96489f70fb847c49c7295a54a1dd896b5bcb7eb4dd81677ded61d5404. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 21.637 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 21.917 |
| [Controls](controls/byte-check.json) | 42 | 0 | 0 | 0 | 9.999 |

Direct byte checks confirm 73 of 90 files. No complete file gained or lost. Controls have make_fun3 and a receive scan, wait_timeout or spawn in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1336 to 1338 of 1649. eunit_server gained auto_super/2, ensure_started/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on saved closure inputs, scan dispatch and retry frame slots. The [first build](initial/first/focused-0.log) still rejected ordinary process effects in the spawn prefix. Check unshadowed process_flag/2 and group_leader/2 before emitting those effects. [Selected tests](combined-tests.json) passed 73/73. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server with valid and invalid regular expressions, linked worker messages, child termination, immediate lookup, successful reply and retry exhaustion. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
