# Part 2250 — Closed atom and tuple result propagation

Base 16e9159aa94af01783698d98bfa68de4b1903b8b. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 0709abe10f73b913fd51ea86856fc23402087488eb5fb6a8adf7a22daea7497f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 29 | 19 | 0 | 0 | 24.791 |
| [Candidates](package/byte-check.json) | 29 | 19 | 0 | 0 | 27.189 |
| [Controls](controls/byte-check.json) | 601 | 0 | 0 | 0 | 73.653 |

Direct byte checks confirm 630 of 649 files. No gains or losses. Controls had is_tagged_tuple or case_end in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2249-binary-state-choices/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1269 to 1280 of 1649. diameter_sync gained '-cancel/1-fun-0-'/1, cancel/1, fetch/2, fetch_keys/1, find/2, go/1, nq/2, pcar/1, plist/1, queued/1, timeout/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on redundant stack slots and tag checks. A fixture diagnosis refused existing disassembly files (eexist). Running that diagnosis alone in a fresh directory succeeded. [Selected tests](combined-tests.json) passed 337/337. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise empty and populated ETS tables, wrong nested shapes, queue operations, callback delivery and bad arithmetic. Fixture line annotations use different source directory paths in erlc and C#. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
