# Part 2499 — Allocate nested predicate projections in X registers through their final guard

Base 32bfb20a150eb6ba84b69a5337cdd40faf3b289f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e1a144bce735cc8a0d4597069cdede6f3476d12cea9c42995d8e00e751dab442. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 16.631 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.309 |
| [Focused controls](controls/byte-check.json) | 226 | 0 | 0 | 0 | 272.587 |

230 of 250 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple checks, two field projections and a local tail without a frame. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 476 to 477 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. '-handle_cast/2-fun-1-'/2 now matches in the normalized comparison.

Restrict the rewrite to closure entries with tuple tests and a common function-clause tail. Preserve X0 on every failing edge. A last projection can take X0 once the last check succeeds. Keep two independent registers for a repeated binding until exact equality succeeds. Re-decode before the existing unused-slot pass.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 75/75 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent stored local predicate fields in a frame even though only a tail call could follow any rejection. The first implementation recognized the single read but missed the inner tuple guard before two repeated-variable projections (72/73 tests and 226/226 controls). The corrected path proves both guards and both field bounds before reassigning slots.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls cover strict numeric inequality, rejection of inner and outer patterns, and unequal repeated variables. Public callbacks cover code change and invalid init. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
