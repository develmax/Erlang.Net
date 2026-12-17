# Part 2301 — Depth-limited recursive list traversal

Base 9975d4cfdd67e067b35b916c58cae5e4b1be8632. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 509a8453673a2a728a9857fa1f4a20f838ca046ba2b57adf17dad64f74755e46. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 21.488 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 22.005 |
| [Controls](controls/byte-check.json) | 34 | 0 | 0 | 0 | 129.808 |

Direct byte checks confirm 69 of 82 files. No complete file gained or lost. Controls contain tuple arity selection, list reads and subtraction in earlier disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850 separately.

[Normalized functions](delta.json) rose from 1401 to 1402 of 1649. sys_core_alias gained ntk_1/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on early frame placement and recursion. [Selected tests](combined-tests.json) passed 25/25. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise Core pattern aliases, empty modules, two head variants, recursion limits, nested rejections and improper list tails. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
