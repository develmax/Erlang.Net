# Part 2282 — Protected result choices and recursive reason dispatch

Base 738810c68f545c0ef6aed8317b419f9e8e792183. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 bf38219cc39026cfcf6037fd5b224028c9c2d414216cd1939c49c890548832d6. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 33 | 15 | 0 | 0 | 23.958 |
| [Candidates](package/byte-check.json) | 33 | 15 | 0 | 0 | 24.758 |
| [Controls](controls/byte-check.json) | 135 | 0 | 0 | 0 | 36.205 |

Direct byte checks confirm 168 of 183 files. No complete file gained or lost. Controls contain try_case or try_case_end in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2278](../part-2278-tagged-effects/README.md) measured 835/850 separately.

[Normalized functions](delta.json) rose from 1362 to 1365 of 1649. ct_gen_conn gained do_start/1, gen_call/3, rc/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on extra spills and repeated tuple tests. The [initial comparison](initial/first/package/delta.json) found a spurious caller line at the local success tail in gen_call/3 and ask/3. Use the local tail emitter on that proven edge. A handler which reads another input retains that input. [Selected tests](combined-tests.json) passed 156/156. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise successful and missing process calls, timeout, logging, nested reasons, unmatched try clauses and failure wrappers. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
