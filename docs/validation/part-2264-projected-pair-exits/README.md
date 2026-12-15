# Part 2264 — Pair projection lifetimes at tail exits

Base a9257c47501cbecb392d7f2d005ff0d06fc9b6ed. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c994785e464ba98e5c0ad1f997f0f09de359041697a9e5cdd34195ec300247be. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 30.753 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 27.916 |
| [Controls](controls/byte-check.json) | 228 | 0 | 0 | 0 | 48.136 |

Direct byte checks confirm 259 of 276 files. No complete file gained or lost. Controls have both case_end and select_val in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1328 to 1329 of 1649. eunit_server gained watch_regexp/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on projection lifetime. A duplicate test constant (CS0102) was renamed before reproducing the parent failure. [Selected tests](combined-tests.json) passed 335/335. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server with valid and invalid regular expressions, pair conversion, preservation of an aliased pair and case_clause. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
