# Part 2500 — Preserve the complete call result on list prefix failures

Base 51d8dafad8037703c8a60bf0b463d718e1f5c65a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 6b77bb8590db5c64f7e5b81114b3be1b795faf496a388bdf47243f872d595d2e. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 16.309 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.832 |
| [Focused controls](controls/byte-check.json) | 850 | 0 | 0 | 0 | 329.636 |

854 of 874 whole files agree. No file gains or losses. Both disjoint lists used one compiler without a compilation cache. This is a partial measurement. The other 492 release files were outside these lists. The [control filter](controls.eval.txt) selects a list extraction, nonempty test, badmatch and external call. The [direct subset](direct-controls.txt) is included in all 850 controls from Part 2438. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 477 to 478 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. '-init/1-fun-0-'/1 now matches in the normalized comparison.

Allow an ordinary call followed by a list pattern of literal heads and a fresh returned suffix. Allocate the return address at the call. Keep X0 live on all badmatch paths and reuse X2 for each successive tail. The common error block follows the successful frame return. Reject repeated variables and nonliteral heads.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 49/49 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained the tail in a Y slot and inverted the last test to jump past badmatch. The first preview excluded lifted functions through a closed-function guard. The second permits ordinary lifted entries without self recursion or a guard handler.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls cover successful suffixes, short lists, individual head mismatches and a separate binding in a mixed pattern. Public callbacks cover exit handling and error paths. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
