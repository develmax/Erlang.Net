# Part 2400 — Allocate independent frames for protected tuple branches

Base d5cd1be3b515765be9e6824ad582df57a0ac79c6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ecbbcad870726588846db3466f1088d86692a2dfb92055e94b27e382fd785c0f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 43 | 5 | 0 | 0 | 17.505 |
| [Candidates](package/byte-check.json) | 43 | 5 | 0 | 0 | 18.03 |
| [Focused controls](controls/byte-check.json) | 17 | 0 | 0 | 0 | 9.474 |

60 of 65 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects try_case with tuple extraction, select_val and trim. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1584 to 1585 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). display/1 now agrees.

Plan disjoint pair rows before emission, select on the first projection and preserve the input through both list guards. Use separate frames for protected conversion, guarded projection and list effects. End the protected region before the success effects and trim only when the fallback input is dead.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 58/58 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated a shared frame before testing the tag and repeated the tuple projections on failure.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture covers protected success, conversion failure, guarded map and unguarded fallback, list iteration and function_clause. Public calls cover three log shapes and the handler lifecycle. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
