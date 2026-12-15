# Part 2314 — Delayed projections across checked calls

Base a7696c53b650ec72a1b0a1c4ad4d3ca026612314. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f2959471a073df45ce95d16738e0ae0b4d357d6bb2b3e0ef8db88b16e04c9f43. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 37 | 11 | 0 | 0 | 21.948 |
| [Candidates](package/byte-check.json) | 37 | 11 | 0 | 0 | 21.975 |
| [Controls](controls/byte-check.json) | 50 | 0 | 0 | 0 | 14.772 |

Direct byte checks confirm 87 of 98 files. No complete file gained or lost. Controls below 350000 disassembly bytes use tagged tuple tests with record and case errors, failed matches around a four-argument call or a framed continuation. One candidate worker and two control workers recompiled each selected path. [Part 2311](../part-2311-record-stack-joins/README.md) measured 839/850 separately.

[Normalized functions](delta.json) rose from 1430 to 1433 of 1649. pubkey_ocsp gained designated_for_ocsp_signing/1, do_verify_signature/4, is_authorized_responder/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on the premature read of projected call arguments. [Selected tests](combined-tests.json) passed 34/34. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise three status paths and nonce construction and rejection in pubkey_ocsp. The record_path fixture covers alias forwarding, nested record checks, boolean decisions, a failed producer match and an unexpected case value. Private pubkey_ocsp functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
