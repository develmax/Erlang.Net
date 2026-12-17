# Part 2313 — Tuple reconstruction and closed comparison guards

Base e5eb59cba107a1894e91263fd21a3f486e85f7cb. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 045715b464b1485801802e69cbea4a232a79c2929d5282580a31be5c9ffcbecb. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 37 | 11 | 0 | 0 | 22.548 |
| [Candidates](package/byte-check.json) | 37 | 11 | 0 | 0 | 21.948 |
| [Controls](controls/byte-check.json) | 225 | 0 | 0 | 0 | 45.075 |

Direct byte checks confirm 262 of 273 files. No complete file gained or lost. Controls below 350000 disassembly bytes contain tuple arity selection, tagged tuples with nested construction or paired ordering comparisons. One candidate worker and two control workers recompiled each selected path. [Part 2311](../part-2311-record-stack-joins/README.md) measured 839/850 separately.

[Normalized functions](delta.json) rose from 1427 to 1430 of 1649. pubkey_ocsp gained enc_pub_key/1, status/2, verify_timestamp/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on reconstructed inputs and redundant comparisons. [Selected tests](combined-tests.json) passed 27/27. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise three status paths and nonce construction and rejection in pubkey_ocsp. The tagged_outputs fixture covers both comparison directions, an exported unknown tag, arity selection, field projection and function_clause. Private pubkey_ocsp functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
