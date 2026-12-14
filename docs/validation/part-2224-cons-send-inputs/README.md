# Part 2224 — Cons send inputs

Base ebff92a1e923ecceba56efe0d862415d88500a78. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 77313c4fea20509b32fecd9b3782457c8985d87bd8a258b0258327ce6737502a. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 24.683 |
| [Trial](initial/trial/report.json) | 0 | 1 | 0 | 0 | 5.359 |
| [Candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 24.838 |
| [Controls](controls/byte-check.json) | 75 | 0 | 0 | 0 | 83.051 |

The selected controls had send, get_list before allocate_heap or adjacent tuple and equality checks in the previous disassembly of 802 controls. One candidate and two control workers used isolated directories without reusing compilation results. All 123 files were compared independently using full byte arrays. 101 match, 22 differ, no gains or losses. 1243 paths were outside this run.

[Normalized functions](delta.json) rose from 1229 to 1230 of 1649 with no losses. diameter_reg:send/3 now matches at 44/47 matching functions. [Residuals](differences.tsv) and [groups](groups.json) retain instruction-level details.

[Windows ERTS](native/package-native.json) loaded and executed two pairs. diameter_reg ran through registration, duplicate insertion, removal, notification and process death. cons_delivery_probe exercised improper tails, an aliased list, private and public send functions, a shadowing generator and failure of a tuple alternative. Output hashes agree. The synthetic private call still differs in constant argument propagation. The fixture is outside the release count.

The [parent](initial/parent-focused.json) failed the new regression. [Selected tests](combined-tests.json) passed 319/319. Layout, admission, source plans and readiness passed. The full regression baseline remains Part 2129. The connected regression and uncached release acceptance remain pending.
