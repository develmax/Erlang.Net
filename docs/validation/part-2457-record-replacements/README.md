# Part 2457 — Keep only the source records across guarded and nested replacements

Base 706b8bd3dcad0515082832ef1ed26addf5c91815. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1b905f7cce846b1a6edbcc6533880dbce4c2ac514b9d3221d62ac4d1054f4099. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 17.176 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 17.206 |
| [Focused controls](controls/byte-check.json) | 15 | 0 | 0 | 0 | 8.244 |

16 of 39 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tagged tuple updates with calls and an atom guard or a closure. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 410 to 412 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). infer_module_app/1 set_arg_anns/3 now match in the normalized comparison.

Separate disjoint nil and atom types before selecting the copy hint. Keep the selector available for case_clause. Retire the closure argument at construction and reuse its register for the deferred list projection. Feed each typed update directly into the following update.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 28/28 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent held transient projections on the stack and missed the disjoint replacement proof.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks guard failures, arbitrary replacement values, nested records, malformed inputs and unequal list lengths. Windows ERTS checks argument rewrites and link construction for installed and unknown modules. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
