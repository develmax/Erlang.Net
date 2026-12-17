# Part 2330 — Parallel list matches and protected reductions

Base c09e02193e5e55cc6813229dccab60d6c3014988. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c1fa4fc9bcb09fbbe8a6d96dd5d10985181752aa6ba31a6c536fc914a4e2fcfe. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 22.321 |
| [Candidates](package/byte-check.json) | 39 | 9 | 0 | 0 | 23.693 |
| [Controls](controls/byte-check.json) | 110 | 0 | 0 | 0 | 27.4 |
| [Other controls](remaining/byte-check.json) | 692 | 0 | 0 | 0 | 254.24 |

Direct byte checks confirm **841 of 850** on one compiler. The gain is megaco_binary_term_id_gen.beam, 16720 bytes, SHA-256 1429cdf039f6af922d2ac08f709f7819f5bb4528ebba060648391af6567ffbc4. No losses. 516 release paths outside this measurement. Controls below 350000 disassembly bytes include functions with catch_end and tuple or list extraction, tuple arity selection with case_end, or list extraction with length and trim. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1456 to 1458 of 1649. megaco_binary_term_id_gen gained encode_ids/6, encode_wildcards3/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on oversized frames and missing trims. [Selected tests](combined-tests.json) passed 62/62. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The zip_jumps fixture covers singleton and recursive reductions, residual inputs, errors and pair or triple continuations. The [original fixture expectation](initial/fixture-reference/first.eval) assumed the singleton-empty clause preceded the two non-empty lists. [OTP](initial/fixture-reference/first.log) showed function_clause after recursion. Corrected that expectation before testing generated code. [Rechecked line handling](native/caught_rows/native.json) on a same-line terminal call. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
