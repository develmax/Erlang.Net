# Part 2263 — List input lifetimes before calls

Base 3dbeea17c3696d58eeb586a5aaf76295bf6e9f65. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f64f821bf2f9c0d7d1c83bdfe2e3c74ddd18ee01c6b7d99b1fa5d53207a5f196. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 27.279 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 30.753 |
| [Controls](controls/byte-check.json) | 310 | 0 | 0 | 0 | 53.666 |

Direct byte checks confirm 341 of 358 files. No complete file gained or lost. Controls previously contained get_list followed by allocate or make_fun3 in disassemblies below 180000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1325 to 1328 of 1649. [Search leads](ordered-call-edges.json) use prior disassemblies of candidates and the Part 2159 census, with overlapping groups. diameter_make gained format/1 and flatten/1. eunit_server gained match_any/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on premature allocation. [Initial compilation](initial/failed-compile.log) failed with CS0119 due to the Pattern method shadowing the type. Qualified the type name and refreshed checksums. [Selected tests](combined-tests.json) passed 357/357. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server start, watch and stop, rejected dictionary versions, a list fold, a successful search, a miss and an improper list. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
