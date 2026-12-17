# Part 2265 — Message columns and timeout stack roots

Base 28decedeb04491ea03e29ced7b4de40e33541299. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c24c2e7c706c67fadfe6d809dfba2c6c48e234bbea541a682e4ca56d1bf5187d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 27.916 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 22.406 |
| [Controls](controls/byte-check.json) | 55 | 0 | 0 | 0 | 48.466 |

Direct byte checks confirm 86 of 103 files. No complete file gained or lost. Controls have loop_rec or wait_timeout in previous disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1329 to 1330 of 1649. eunit_server gained command_wait/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on column scheduling, unconsumed fields and timeout trimming. [First iteration](initial/first/package/delta.json) corrected the frame but left the constant tuple branch on the previous path. Extended constant analysis and tested that branch. The independent execution probe retains the scalar return. [Selected tests](combined-tests.json) passed 56/56. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server with valid and invalid regular expressions, selective matching, unmatched message retention, returned payload, immediate and delayed timeout paths. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
