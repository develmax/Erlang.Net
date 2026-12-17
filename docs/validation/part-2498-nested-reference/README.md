# Part 2498 — Keep the projected result in X0 across a repeated outer tag check

Base 458420e1e683c5c35f9e916f7e3a3fdc7b1c1222. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 efa55660b77d284120771eaaad5ffc512a5b81cea8237769a43838551241056a. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.099 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.631 |
| [Focused controls](controls/byte-check.json) | 11 | 0 | 0 | 0 | 153.717 |

15 of 35 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a tagged tuple, projection, local framed tail, case_end and badmatch. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 475 to 476 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. get_referenced_type/2 now matches in the normalized comparison.

Require two owned retry edges, identical outer tag and arity, independent badmatch and case failure labels and a terminal child call. Route the first rejection directly to case_end. Leave X0 intact on the nested rejection and retain just the return address.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 58/58 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The first admission attempt rejected an external output path. Kept its failure and placed the admission and MFA receipts under the active checkout artifacts, preserving isolated builds on D. The parent spilled a projected record into Y0, retested its outer tag after either rejection and reloaded the same result on both terminal paths.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls exercise immediate and recursive results, badmatch and case_clause. The public probes cover empty preparation and malformed selective decode configuration. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
