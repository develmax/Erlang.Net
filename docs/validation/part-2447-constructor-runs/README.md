# Part 2447 — Share nested constructor scheduling across guarded case arms

Base 20d88d9fb5bcc1bcb001c13f78c71ada56c55f3d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ed2d59ac697aeca0c5d5fa23d168e672d54a60f33c2ae3a8c696f19d73c03fc7. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 18.862 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 16.866 |
| [Focused controls](controls/byte-check.json) | 2 | 0 | 0 | 0 | 4.58 |

2 of 26 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects integer tests with short literal dispatch, tuples and list construction. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 397 to 398 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). make_pattern/1 now matches in the normalized comparison.

Partition consecutive literal keys at each guard. Keep the pair key in X1 and the selector in X0, then share the existing constructor planner and instruction writer. Fold closed terms and allocate the entire remaining heap demand on each selected edge. Preserve the original input until the guard has passed.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 43/43 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent put both tuple fields and intermediate products on the stack, even when a complete nested product was constant.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Both images test literal, integer, wrong-type and exceptional results, including original function_clause arguments in the fixture. Public make_pattern/1 checks the complete nested trace specification. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
