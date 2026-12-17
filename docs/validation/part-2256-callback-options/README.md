# Part 2256 — Register reuse in callback option lists

Base fb6085c18e7fc82775353053b4f4b491154d2710. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 93778c24cb54505dc5fefb6cc1862e1e480f160c3eaef7b7766884ce0e07c464. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 30 | 18 | 0 | 0 | 26.059 |
| [Candidates](package/byte-check.json) | 30 | 18 | 0 | 0 | 24.76 |
| [Controls](controls/byte-check.json) | 309 | 0 | 0 | 0 | 44.876 |

Direct byte checks confirm 339 of 357 files. No gains or losses. Controls had make_fun3 in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2253-correlated-dispatch/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1309 to 1311 of 1649. xmerl_eventp gained stream/2, stream_sax/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on the option-list frame and trim checks. [Selected tests](combined-tests.json) passed 375/375. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise streaming XML with DTD declarations, two callback contexts, successful invocation of the assembled functions and unchanged error returns. Fixture line annotations use different source directory paths in erlc and C#. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
