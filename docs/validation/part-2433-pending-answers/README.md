# Part 2433 — Share message projections and retain a full failed match across reply branches

Base 8eef15d6b234043824358fdba2648e70b7bb1ee2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f7968dced3574d56c8ed138993c94d55ae2781faaf87b9d81f58d9b3893a0cb0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 16.975 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 17.008 |
| [Focused controls](controls/byte-check.json) | 1 | 0 | 0 | 0 | 4.297 |

48 of 49 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects arity and tag selection, send, trim and badmatch. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1643 to 1644 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). handle_msg/2 now matches in the normalized comparison.

Share tuple width and atom selection. Require a proven record and a nonreturning protected call. Preserve the whole match on both failures, project its suffix after sending, and trim all dead arguments before the final reply.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The old dispatch missed the two distinct trim points.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Check ignored shapes, forwarding, a successful extraction, missing and malformed entries, the reply and the final exit after a caught exit. The fixture uses a safe reuse update where a unique input can also accept an in-place update. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
