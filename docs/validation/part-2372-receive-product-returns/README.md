# Part 2372 — Tuple results through receive loops

Base 93933fd48cb0ea325c8114436f7af53078aafa15. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a425f8d5827943ae1ffd59579410da6e6d59f36f376df55c549577051ca8a3ad. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2371](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 21.777 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 32.38 |
| [Focused controls](controls/byte-check.json) | 52 | 0 | 0 | 0 | 25.195 |

93 of 100 whole files agree. No file gains or losses. The [controls](affected.txt) include timed receives with tuple construction and branches with tuple projection, swap and trim. One worker per list, serial execution. Source and output directories were separate. Only reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1533 to 1535 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). In erts_code_purger both do_purge/2 and do_soft_purge/2 now match. Each uses two initial slots. Both fields can remain in the tuple past an independent checked call. The other path forwards one field directly to the consumer.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) check both projection schedules and a timeout which returns an atom. The same test host ran against each compiler. 62/62 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS](native/package-native.json) covers recursion, bypass, timeout, delivery, badmatch and case_clause. [Public calls](native/public/results.json) exercise purge and soft_purge of an absent module in isolated VMs. [Loading](native/smoke.json) is separate. No active code was purged. The worker scenario is modeled by the local synthetic fixture. Full regression and uncached corpus acceptance are pending.
