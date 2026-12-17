# Part 2502 — Sink tuple reads across closure creation on exclusive result branches

Base 2e516c1999344c09a468b36b430c9f111f0b56b2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e50c63bf195ba921fce66d66062b821bf4667134f6100317ce2eb0f43cf718a5. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.111 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 21.022 |
| [Focused controls](controls/byte-check.json) | 635 | 0 | 0 | 0 | 371.457 |

639 of 659 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a tuple projection, a non-tail call and closure creation or an exact comparison. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 479 to 480 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. do_close/1 now matches in the normalized comparison.

Follow the unique forward edge from a result switch or an exact comparison on X0. Pass heap checks and closure creation only with the existing def-use, stable slot and tuple lifetime proofs. Avoid extending the life of a dying tuple to recompute a single field. After compaction, recover the missing kill of a consumed callback only where the linear suffix proves that its slot has no remaining reads or writes and another slot is live.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 80/80 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a separate record field across a call even though the owning tuple was already live on the selected arm. The first preview reduced the frame width but missed the trim on a consumed callback. The next preview matched the release function but the synthetic example retained a later clear (77/78 focused tests and 635/635 controls). Coalesce that singleton clear only where the suffix never accesses its old value.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls cover both decisions, ordered effects, malformed input, and a control where the tuple dies at the call. Public callbacks cover code change, termination and an invalid cast. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
