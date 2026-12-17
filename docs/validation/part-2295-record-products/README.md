# Part 2295 — Record defaults and terminal tuple projections

Base ef6b1c894d71f0e4d0b73329ed8efcd720a7aab1. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1a11c2beb9baeb55968339c313cda82ac1631e034d220a085f9fd147157c1504. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 23.288 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 25.322 |
| [Controls](controls/byte-check.json) | 98 | 0 | 0 | 0 | 131.599 |

Direct byte checks confirm 133 of 146 files. No complete file gained or lost. Controls contain update_record in previous disassembly or the release inline option. One candidate worker and two control workers recompiled each selected path. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850 separately.

[Normalized functions](delta.json) rose from 1391 to 1393 of 1649. sys_core_alias gained sub_fold/2, sub_take_keys/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on eager tuple projections and record scheduling. The [first run](initial/first/focused-0.json) reached 1392/1649 and still projected the second element early. Applying the rewrite after call projection scheduling fixed the failure. Direct field construction must remain after the earlier default while an inlined argument precedes it. [Selected tests](combined-tests.json) passed 123/123. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise Core pattern aliases, empty modules, shared record updates, direct and inlined construction, both branch outcomes and invalid records. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
