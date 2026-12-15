# Part 2315 — Sibling closure lists and checked conjunctions

Base 96752e6d6ef2d840b11350a1853cc690d0ff96a2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d0efadc810fd3b04051eb4978d6721deb03908295456b332727a5ebd45f615c3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 37 | 11 | 0 | 0 | 21.975 |
| [Candidates](package/byte-check.json) | 37 | 11 | 0 | 0 | 24.504 |
| [Controls](controls/byte-check.json) | 32 | 0 | 0 | 0 | 18.085 |

Direct byte checks confirm 69 of 80 files. No complete file gained or lost. Controls below 350000 disassembly bytes include functions with multiple closure allocations or a projected short-circuit operand. One candidate worker and two control workers recompiled each selected path. [Part 2311](../part-2311-record-stack-joins/README.md) measured 839/850 separately.

[Normalized functions](delta.json) rose from 1433 to 1435 of 1649. pubkey_ocsp gained '-check_responder_authorization/4-fun-1-'/3, check_responder_authorization/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on separate closure allocation and unproven record checks. [Selected tests](combined-tests.json) passed 27/27. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise three status paths and nonce construction and rejection in pubkey_ocsp. The fun_paths fixture covers ordered short-circuit behavior, suppressed callbacks, record entry checks, and a non-boolean input. Private pubkey_ocsp functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
