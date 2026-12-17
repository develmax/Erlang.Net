# Part 2289 — Caught results and retained call arguments

Base 993fe380655fc3560d2409d824ffca6a46546b6e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 0f789b1a03341f146d534231924d9fc73ff35ac75d70ae5d57d5eb9eca2b27b5. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 34 | 14 | 0 | 0 | 23.625 |
| [Candidates](package/byte-check.json) | 34 | 14 | 0 | 0 | 27.646 |
| [Controls](controls/byte-check.json) | 543 | 0 | 0 | 0 | 74.36 |

Direct byte checks confirm 577 of 591 files. No complete file gained or lost. Controls contain catch_end or trim in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2286](../part-2286-state-dispatch/README.md) measured 836/850 separately.

[Normalized functions](delta.json) rose from 1376 to 1380 of 1649. edoc_macros gained expand_tag/5, expand_tags/3, macro_content/2, version_macro/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on redundant stack roots. A handler reading two inputs must retain both. [Selected tests](combined-tests.json) passed 181/181. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise EDoc expansion, escaped characters, nested input, caught failures, reporting, propagation, bad records and list concatenation, callbacks, missing processes and timeouts. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
