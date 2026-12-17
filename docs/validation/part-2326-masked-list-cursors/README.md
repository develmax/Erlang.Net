# Part 2326 — Checked list cursors and arity-specific tag proofs

Base abe59a378cb58f39b0a436c0c7eea3606bfc7820. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 b7ec7ff044019ee337105c764eb3329594e7542f0474dc1241320a0d578d1ab2. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 38 | 10 | 0 | 0 | 20.832 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 22.903 |
| [Controls](controls/byte-check.json) | 104 | 0 | 0 | 0 | 28.867 |

Direct byte checks confirm 142 of 152 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with list extraction and arithmetic involving a mask, shift or swap, or a local call with tuple arity selection and field projection. One candidate worker and two control workers recompiled each selected path. [Part 2319](../part-2319-eager-predicate-loops/README.md) measured 840/850 separately.

[Normalized functions](delta.json) rose from 1452 to 1453 of 1649. megaco_binary_term_id_gen gained decode_id_level/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on early allocation and an extra slot for the updated accumulator. [Selected tests](combined-tests.json) passed 122/122. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise encoding and decoding with and without both wildcard kinds. The shift_cursor fixture covers a changed mask and boundary, valid decoding across elements, zero length, empty input, non-integer heads and a skipped head. [Exports](native/smoke.json) match. [Rechecked tuple selection](native/reverse_tags/native.json) covers an ambiguous tag on one width, with the other size proofs retained. Complete regression and release acceptance pending.
