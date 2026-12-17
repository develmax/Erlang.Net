# Part 2432 — Preserve typed recursive counters through conditional list effects

Base 6a4ebeeadecd58d145b398ebf6ccb3e8121be053. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 3e84166e5c57eb97a4e2ee2f515835425babec483dfc0fc8be9a7e192ebe264b. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 17.452 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 16.975 |
| [Focused controls](controls/byte-check.json) | 12 | 0 | 0 | 0 | 6.804 |

59 of 60 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects list cell, exact equality, tagged tuple, trim and framed tail. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1642 to 1643 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). kill_all_procs_1/3 now matches in the normalized comparison.

Prove a pid and a nonnegative counter at every entrance, read the head once and trim the dead head only before the conditional effect. Keep the original frame on the skip edge.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent extracted a second list cell and repeated the empty test without releasing the head.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Check empty, skipped, repeated, matched and improper lists, message count and the final branch. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
