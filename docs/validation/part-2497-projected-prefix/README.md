# Part 2497 — Forward a projected call result into an append before record update

Base c0da5cf550a7c97b1ca2218e39c1f7e8bbb529bc. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1ea7f9ee9bc7ad532870cbc9e0af01957c2d48c958f0f0d26fe34eb895731b26. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 16.576 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.099 |
| [Focused controls](controls/byte-check.json) | 66 | 0 | 0 | 0 | 180.435 |

70 of 90 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a field read, local and external calls and a record update. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 474 to 475 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. prepend_error/1 now matches in the normalized comparison.

Use the caller record proof or emit the checked badrecord exit before allocating. Save the original tuple and keep the result of the field conversion in X1. Use the fresh append copy hint and add a list type only when all successful converter clauses prove a proper tail.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 55/55 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent stored a temporary call result across a literal move, cleared it with a trim and left the appended field untyped with a reuse hint.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls cover a checked private call, the open record check, binary and numeric inputs, function_clause and badrecord. The public calls exercise the event filter. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
