# Part 2323 — Counted head selection and arithmetic products

Base b819cfc260c618232824c6ae857b8eb361e664ae. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f6a635f626212d0cbef7fa6daf815bb31addf5aa7d5b6f75089f75eb029a3196. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 20.444 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 21.328 |
| [Controls](controls/byte-check.json) | 30 | 0 | 0 | 0 | 13.804 |

Direct byte checks confirm 68 of 78 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with list extraction, selection and a GC BIF, or a left shift and tuple construction. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1448 to 1450 of 1649. megaco_binary_term_id_gen gained encode_id_level2/4, encode_wildcard/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on repeated head extraction and arithmetic results. [Selected tests](combined-tests.json) passed 33/33. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The digits fixture covers reordered keys, a different stride, short and long inputs, invalid singleton tails, ordered and equal operands and a floating-point shift count. [Exports](native/smoke.json) match. The synthetic scan still emits an extra list test because length in a sibling argument establishes proper-list evidence. Track that proof in the following package. Complete regression and release acceptance pending.
