# Part 2290 — Shared pair guards and retained tuple fields

Base 549742fac4561d587808250235f0519044cece27. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 326d5d1f69cbc3e991bf83c31f41f923ea27b7e40ff63b4ce1fec0e8fd45370b. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 34 | 14 | 0 | 0 | 27.646 |
| [Candidates](package/byte-check.json) | 34 | 14 | 0 | 0 | 29.679 |
| [Controls](controls/byte-check.json) | 289 | 0 | 0 | 0 | 58.922 |

Direct byte checks confirm 323 of 337 files. No complete file gained or lost. Controls contain update_record, is_function2 or both swap and test_arity in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2286](../part-2286-state-dispatch/README.md) measured 836/850 separately.

[Normalized functions](delta.json) rose from 1380 to 1383 of 1649. edoc_macros gained check_defs/1, expand_macro/5, expand_tags/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on duplicate guards and live roots. The negative changes the first producer to an opaque get/1 result and requires both arity checks. [Selected tests](combined-tests.json) passed 279/279. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise EDoc expansion, mixed records and ordinary list entries, function arity, malformed heads, diagnostic arguments, delayed projections and badmatch. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
