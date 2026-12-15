# Part 2310 — Record dispatch and checked callback arity

Base b67ed88d7f1ef78620db632642e8ca269d0ac196. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9572646aca1edd3d27fba84a22f31ab1cc9becead0ddf22f32ff679668ef0258. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 36 | 12 | 0 | 0 | 20.207 |
| [Candidates](package/byte-check.json) | 36 | 12 | 0 | 0 | 19.827 |
| [Controls](controls/byte-check.json) | 19 | 0 | 0 | 0 | 7.529 |

Direct byte checks confirm 55 of 67 files. No complete file gained or lost. Controls below 350000 disassembly bytes contain update_record with call_fun or keysearch. One candidate worker and two control workers recompiled each selected path. [Part 2303](../part-2303-guarded-state-traversal/README.md) measured 838/850 separately.

[Normalized functions](delta.json) rose from 1420 to 1421 of 1649. ttb_et gained calltrace_filter/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on record dispatch and callback arity. The first diagnostic directory [refused to overwrite an earlier fixture](initial/baseline/fx-diagnose.log). The final synthetic input used a fresh directory. [First pass](initial/first/package/delta.json) matched the fixture but left both ttb_et functions different. The proof now follows a successful field read in a preceding call before a direct tail invocation. [Selected tests](combined-tests.json) passed 35/35. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a rejected collector event in ttb_et and two closures, both tuple positions, default values, rejected cases and badmatch in routed_fields. Private ttb_et functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
