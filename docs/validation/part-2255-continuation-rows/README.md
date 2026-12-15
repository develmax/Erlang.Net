# Part 2255 — Shared continuation rows and record selectors

Base eda95c5c871b756f5b2f034b55e3cced551fd4da. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 05ed961bfa4f6f767c6aaf7bd78176cff7722502a4308a17ea4bae3d0a3df2a9. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 30 | 18 | 0 | 0 | 22.332 |
| [Candidates](package/byte-check.json) | 30 | 18 | 0 | 0 | 26.059 |
| [Controls](controls/byte-check.json) | 296 | 0 | 0 | 0 | 39.431 |

Direct byte checks confirm 326 of 344 files. No gains or losses. Controls had case_end, tuple arity selection or update_record in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2253-correlated-dispatch/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1304 to 1309 of 1649. xmerl_eventp gained close/1, cont/3, path_locate/3, rules_read/3, rules_write/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on the continuation and projection frame checks. [Selected tests](combined-tests.json) passed 418/418. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise streaming XML with DTD declarations, both head arities, an unmatched selector, a failing cleanup, table creation, lookup, duplicate bag entries and nested search. The [initial assembly](initial/trial/xmerl_eventp.gen) still showed distinct tag projections. Atom objects with equal names must compare by value. Fixture line annotations use different source directory paths in erlc and C#. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
