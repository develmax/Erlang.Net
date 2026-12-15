# Part 2317 — Nested matches and proven maybe results

Base d284c929489f739236ffbdff999b705bebc69051. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 0d364d53a86db964343db45402cbf5ee7a2294eb1991324f4a506eabd3786b18. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 37 | 11 | 0 | 0 | 24.315 |
| [Candidates](package/byte-check.json) | 37 | 11 | 0 | 0 | 23.038 |
| [Controls](controls/byte-check.json) | 121 | 0 | 0 | 0 | 32.438 |

Direct byte checks confirm 158 of 169 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with both match and record failures or a tail call with multiple tests and projections. One candidate worker and two control workers recompiled each selected path. [Part 2311](../part-2311-record-stack-joins/README.md) measured 839/850 separately.

[Normalized functions](delta.json) rose from 1437 to 1438 of 1649. pubkey_ocsp gained verify_response/5. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on nested matches spanning conditional calls. [Selected tests](combined-tests.json) passed 28/28. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise three status paths and nonce construction and rejection in pubkey_ocsp. The checked_flow fixture covers stale and rejected values, badmatch, badrecord, success and the order of message sends. [Direct verify_response/5 execution](native/verify-calls/results.json) covers badmatch, badrecord, stale dates and an empty responder list on both images. The generated run waited for emission after the initial path check came before the file existed. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
