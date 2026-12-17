# Part 2324 — Shared catch projections and successful argument checks

Base f4af603edf84eaa3c65097311f925feec04ab980. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 4c95a0e52b097c29e31e1fee566ad4c148aff0b24780b89a7261f6090cb061ec. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 21.328 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 23.867 |
| [Controls](controls/byte-check.json) | 75 | 0 | 0 | 0 | 20.406 |

Direct byte checks confirm 113 of 123 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with list extraction, selection and a GC BIF, or catch_end and tuple projection. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1450 to 1451 of 1649. megaco_binary_term_id_gen gained encode_wildcards/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on duplicate extraction of the caught reason. [Selected tests](combined-tests.json) passed 50/50. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The catch_select fixture covers a local success continuation, a retained value, a specific exit and another exit. [Exports](native/smoke.json) match. [Rechecked scan](native/digits/native.json) covers the additional proper-list proof from the sibling length call. Complete regression and release acceptance pending.
