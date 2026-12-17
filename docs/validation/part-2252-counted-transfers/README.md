# Part 2252 — Checked transfers and dynamic application

Base 520595b489aeb266f1e736a862a2bc9475e96651. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f97fd3f4b850fcca85f51a096e2a6b0514c2340443499d6229b09146f95f69d5. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 29 | 19 | 0 | 0 | 22.525 |
| [Candidates](package/byte-check.json) | 29 | 19 | 0 | 0 | 23.397 |
| [Controls](controls/byte-check.json) | 271 | 0 | 0 | 0 | 35.622 |

Direct byte checks confirm 300 of 319 files. No gains or losses. Controls had select_tuple_arity or badmatch in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2249-binary-state-choices/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1286 to 1290 of 1649. diameter_sync gained dq/4, dq/5, dq/6, eval/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on redundant queue slots and delayed pattern failures. [Selected tests](combined-tests.json) passed 244/244. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise queue head and non-head removal through the public callback, delivery to the new head, empty queue and arithmetic failures, and dynamic calls from tuples, lists and function values. Fixture line annotations use different source directory paths in erlc and C#. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
