# Part 2329 — Delayed handlers and protected cursor joins

Base e3c19e454edc183aa055630b01573db59b657cde. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 95c8758352492369fd6859dfe0a0e63ffe9ee9b87ae77931f88cdb4e121d4195. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 21.599 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 22.321 |
| [Controls](controls/byte-check.json) | 108 | 0 | 0 | 0 | 26.222 |

Direct byte checks confirm 146 of 156 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with catch_end and tuple or list extraction, or tuple arity selection with case_end. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1455 to 1456 of 1649. megaco_binary_term_id_gen gained decode_ids/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on a frame at the entry before terminal tests. [Selected tests](combined-tests.json) passed 46/46. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The caught_rows fixture covers success, singleton and general residuals, nested exits, an unexpected caught value and malformed input. [Exports](native/smoke.json) match. The compact fixture still lacks the reverse call line when it coincides with the function line. Track this separately. Complete regression and release acceptance pending.
