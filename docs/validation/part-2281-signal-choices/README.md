# Part 2281 — Forwarded monitor references and signal choices

Base 8d8d134e4654667bdecf84c62aa9241114877cf1. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c36e18b27f04f065fa760903c7928a2360d75cb0f40e4dc56a40ebef3ead8042. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 33 | 15 | 0 | 0 | 25.607 |
| [Candidates](package/byte-check.json) | 33 | 15 | 0 | 0 | 23.958 |
| [Controls](controls/byte-check.json) | 64 | 0 | 0 | 0 | 12.568 |

Direct byte checks confirm 97 of 112 files. No complete file gained or lost. Controls contain loop_rec, erlang:monitor, make_ref or a nullary call_fun in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2278](../part-2278-tagged-effects/README.md) measured 835/850 separately.

[Normalized functions](delta.json) rose from 1358 to 1362 of 1649. ct_gen_conn gained '-do_within_time/4-fun-0-'/3, do_within_time/4, down/4, rc/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on missing marker binding and retirement. Exporting the receive target invalidates the closed-call proof. The [first pass](initial/first/package/delta.json) left untyped comparisons in rc/3 and an extra slot across the captured call. Allow distinct named ignored variables and relocate the last live capture before invocation. The revised fixture exercises the closure and named variable. [Selected tests](combined-tests.json) passed 61/61. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise finite and infinite calls, timeout cleanup, successful linked exits, stale EXIT and DOWN messages, logging and options. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
