# Part 2260 — Live results in tuple and record construction

Base 44c4325d11dca434510f2de4e2c29674098520f0. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c632752e551cc93323e8ca9fb3c573acb9e8453781a9c19d4cfd75f0ae1b1910. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 22.724 |
| [First](initial/first/package/byte-check.json) | 30 | 18 | 0 | 0 | 24.352 |
| [First controls](initial/first/controls/report.json) | 50 | 0 | 0 | 0 | 15.741 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 29.328 |
| [Controls](controls/byte-check.json) | 50 | 0 | 0 | 0 | 19.693 |

Direct byte checks confirm 81 of 98 files. The first compiler lost diameter_reg:subscribe/2 despite 455 passing checks. The [regression](initial/early-focused.json) reproduced its entry argument reversal. Incoming arguments now use their definition order, independent of save scheduling. The full file recovered. No final whole-file gain or loss. Controls have a saved nullary external result or a nil check on Y in previous disassembly up to 230000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1319 to 1321 of 1649. diameter_dist gained attach/2 and eunit_server gained server_init/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent failure](initial/parent-focused.json) on an excess result slot. [Selected tests](combined-tests.json) passed 120/120. Layout, source plans, admission and readiness passed. A [fixture disassembly collision](initial/baseline/fx-diagnose.log) was isolated in a new output directory.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server start and stop, hashing, an empty service set, ordered record construction, retained inputs, messages, invalid input and intervening dictionary writes. The intermediate call still uses a saved value where OTP also keeps an X alias. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
