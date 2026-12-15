# Part 2277 — Counted list tails and aligned binary scans

Base a6b85515ee675d986a5730dcad4c54538523748c. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 fb890c74965e8254b1c47f9b4b341ccecfcd70fa15399898689e429c641a8d6f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 32 | 16 | 0 | 0 | 22.94 |
| [Candidates](package/byte-check.json) | 32 | 16 | 0 | 0 | 22.972 |
| [Controls](controls/byte-check.json) | 195 | 0 | 0 | 0 | 41.543 |

Direct byte checks confirm 227 of 243 files. No complete file gained or lost. Controls contain bs_set_position or both case_end and get_list in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1351 to 1353 of 1649. diameter_dist gained session_id/2, split/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on frame placement and cursor lifetime. An [initial diagnostic](initial/before-scan/old-fx-diagnose.log) encountered an existing disassembly. Archived it and ranked the extended fixture in an empty output pair. The [first pass](initial/first/package/counted_tails.gen) retained an invariant atom across the recursive call in take/3. Rematerialize only a common literal confirmed at every incoming call. The exported negative control excludes unknown lengths and types from the fast path. [Selected tests](combined-tests.json) passed 92/92. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise truncated and padded packets, bounded and unbounded searches, repeated separators, improper tails, badmatch, case_clause, routing and hashes. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
