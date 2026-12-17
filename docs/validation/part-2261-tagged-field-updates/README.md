# Part 2261 — Record field updates behind tuple tag selection

Base 174e8806af4fc69f2b5769e9d99cfe78ad4111e8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d6992395c0c5a207a0ce021872cbef6dfa1645676fecd5c4e20653d19787f261. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 29.328 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 26.103 |
| [Controls](controls/byte-check.json) | 80 | 0 | 0 | 0 | 135.328 |

Direct byte checks confirm 111 of 128 files. No complete file gained or lost. Controls have both update_record and select_val in previous disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1321 to 1323 of 1649. eunit_server gained add_watch/2, delete_watch/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on allocation before tag selection. [Selected tests](combined-tests.json) passed 244/244. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server start, watch and stop, record updates, an unmatched tag, a bad record and a fallback clause. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
