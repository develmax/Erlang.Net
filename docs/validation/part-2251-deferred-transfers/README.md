# Part 2251 — Deferred calls, projections and selective receive

Base baafa7294713afaf12d48e162234d3e0e561047b. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 cca6164ec3cd5b5cfbb6fc80e9c41e5251d0713e0f4bc46943ca4276ebc6fdca. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 29 | 19 | 0 | 0 | 27.189 |
| [Candidates](package/byte-check.json) | 29 | 19 | 0 | 0 | 22.525 |
| [Controls](controls/byte-check.json) | 324 | 0 | 0 | 0 | 40.632 |

Direct byte checks confirm 353 of 372 files. No gains or losses. Controls had loop_rec or swap in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2249-binary-state-choices/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1280 to 1286 of 1649. diameter_sync gained cancel_timer/1, flush/2, reply/2, req/3, req/4, send_timeout/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on extra timer slots, delayed checks and failure paths. [Selected tests](combined-tests.json) passed 228/228. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise ETS lookups, timer creation and cancellation, immediate delivery, asynchronous dispatch, middle queue removal and failed lookup. A separate receive probe checks exact integer versus float matching, preservation of unmatched messages and timeout stack identity. Fixture line annotations use different source directory paths in erlc and C#. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
