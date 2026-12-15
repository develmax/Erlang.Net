# Part 2312 — Single-valued pattern columns and projected case operands

Base 7afb30953f1aa514d8800b38b4313761f1163549. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e7c8292d3f6b17e98a9a383e252c2230d0ce9574d48c6b28081b8e2900e8467c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 37 | 11 | 0 | 0 | 20.82 |
| [Candidates](package/byte-check.json) | 37 | 11 | 0 | 0 | 22.548 |
| [Controls](controls/byte-check.json) | 147 | 0 | 0 | 0 | 30.482 |

Direct byte checks confirm 184 of 195 files. No complete file gained or lost. Controls below 350000 disassembly bytes have tagged tuple checks with a literal tuple comparison, short binary guards with tuple construction, or multiple record checks and case failures. One candidate worker and two control workers recompiled each selected path. [Part 2311](../part-2311-record-stack-joins/README.md) measured 839/850 separately.

[Normalized functions](delta.json) rose from 1422 to 1427 of 1649. pubkey_ocsp gained decode_response_bytes/1, get_nonce_extn/1, get_nonce_value/1, get_public_key_rec/1, verify_nonce/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on field pattern decomposition and needless tuple construction. [Selected tests](combined-tests.json) passed 41/41. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise nonce extension construction and rejection in pubkey_ocsp. The field_keys and project_fields fixtures cover integer versus float keys, improper tails, variable equality, missing values, nested badrecord and fallback tuples. Private pubkey_ocsp functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
