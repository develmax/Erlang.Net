# Part 2266 — Guarded effects at shared continuations

Base fc38e0361859016fa10c395f8964753649adbb6f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9f94ec3e93ad7304a13a181a0b38fd382da3802ca9825bb1b11d655a8f6e45bf. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 22.406 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 22.499 |
| [Controls](controls/byte-check.json) | 138 | 0 | 0 | 0 | 200.877 |

Direct byte checks confirm 169 of 186 files. No complete file gained or lost. Controls have local calls and is_pid or is_atom in previous disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1330 to 1331 of 1649. eunit_server gained command/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on guarded local calls with a dead fallback value. [Selected tests](combined-tests.json) passed 208/208. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server with valid and invalid regular expressions, effects on atom and pid inputs, skipped effects, badarg, name resolution and a preceding call that clobbers entry X registers. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
