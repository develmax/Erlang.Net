# Part 2448 — Reuse the product scheduler across pure tagged tuple branches

Base 31f8c5bf40598b968b00a0c1bc9779b583910002. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 465bccc208148c2d7cd4eb5ddbf5f952de36f4cfc27cbef16fb09cb11ad624ee. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 16.866 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 21.82 |
| [Focused controls](controls/byte-check.json) | 95 | 0 | 0 | 0 | 364.606 |

95 of 119 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects atom dispatch with tuple and list construction and a call frame. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 398 to 399 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). parse_seq_event/5 now matches in the normalized comparison.

Separate the tuple and width checks from the tag dispatch. Bind fields once and reject rebinding the selector or other repeated variables. Share atom operands in constructor value numbering and use the existing last-use allocator without a stack frame on pure arms. Reserve the list and empty call frame only for the effectful fallback.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 35/35 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The initial preview hit CS0119 where the emitter Pattern method hid the syntax type. Qualifying the type repaired the build. The first compiled preview handled the three-argument fixture but the projection entry gate excluded arities above three, leaving 398 of 679 unchanged. Dispatch before that restriction and cover the wide form too. The parent reserved a stack frame before inspecting the selector and did not reuse repeated nested products.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Both images check all three alternatives, wrong input shapes, unknown tags and fallback effects. The fixture retains tests for bound fields, repeated names and guard failure. Public parse_event/2 checks the entire event record with both timestamp forms. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
