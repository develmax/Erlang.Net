# Part 2316 — Maybe retry edges and tagged projections

Base 15eabc55e6bde664cda4c5f55ab436340cc11f53. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 91427c20b4f8bf56837fa5df5e8f2ac50480171e404b02e6e958c81da55d5265. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 37 | 11 | 0 | 0 | 24.504 |
| [Candidates](package/byte-check.json) | 37 | 11 | 0 | 0 | 24.315 |
| [Controls](controls/byte-check.json) | 120 | 0 | 0 | 0 | 35.123 |

Direct byte checks confirm 157 of 168 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with a tested list followed by a tail call or a tagged selection and BIF. One candidate worker and two control workers recompiled each selected path. [Part 2311](../part-2311-record-stack-joins/README.md) measured 839/850 separately.

[Normalized functions](delta.json) rose from 1435 to 1437 of 1649. pubkey_ocsp gained is_responder_cert/2, verify_signature/7. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on a retry loop and tagged dispatch. [Selected tests](combined-tests.json) passed 65/65. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise three status paths and nonce construction and rejection in pubkey_ocsp. The scan_choices fixture covers empty and exhausted lists, repeated predicate failures, success, argument order and unknown tags. Private pubkey_ocsp functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
