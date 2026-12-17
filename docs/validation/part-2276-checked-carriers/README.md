# Part 2276 — Tuple checks across local calls

Base f00693c48b0fc5f615ddfe2640f363c5da019ec6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 5e2520ef8a8bb70a221c17170d28e64ad6edf5e850b6a3e1471421e5355479a5. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 32 | 16 | 0 | 0 | 22.71 |
| [Candidates](package/byte-check.json) | 32 | 16 | 0 | 0 | 22.94 |
| [Controls](controls/byte-check.json) | 49 | 0 | 0 | 0 | 16.163 |

Direct byte checks confirm 81 of 97 files. No complete file gained or lost. Controls contain apply/3 or both badmatch and trim 2,2 in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1349 to 1351 of 1649. diameter_dist gained default/4, route_session/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on duplicate shape tests and frame lifetime. The exported negative control requires badmatch. [Selected tests](combined-tests.json) passed 285/285. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise direct return, missing and literal options, badmatch, dynamic apply arguments, routing, initialization and hashes. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
