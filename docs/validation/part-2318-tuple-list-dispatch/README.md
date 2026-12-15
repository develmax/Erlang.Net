# Part 2318 — Tuple selection and delayed list projections

Base 0be9bfd2abf53725f035795e37bb65864ad791e8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e583640fe58064b73949ed90a15a9c5319265fe001b3a95ab6ab115db1bb27f7. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 37 | 11 | 0 | 0 | 23.038 |
| [Candidates](package/byte-check.json) | 37 | 11 | 0 | 0 | 23.022 |
| [Controls](controls/byte-check.json) | 132 | 0 | 0 | 0 | 30.544 |

Direct byte checks confirm 169 of 180 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with tuple arity and value dispatch or list construction from split heads with an allocated heap and a tuple result. One candidate worker and two control workers recompiled each selected path. [Part 2311](../part-2311-record-stack-joins/README.md) measured 839/850 separately.

[Normalized functions](delta.json) rose from 1438 to 1439 of 1649. pubkey_ocsp gained handle_trace/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on tuple dispatch before a heap check. [Selected tests](combined-tests.json) passed 47/47. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise three status paths and nonce construction and rejection in pubkey_ocsp. The event_text fixture covers closed and open lists, nested records, formatting, invalid arguments and all four dispatch arms. The public handle_trace/3 exercise covers four arms and function_clause. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
