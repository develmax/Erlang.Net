# Part 2512 — Order free variables by the tuple match that binds them

Base b4d0239cf1e238a58b0d1d0855fb4e450cae7630. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c8e0d06429910d6e39c5e44c872ddddae7e0b53c56271fae090e5fb0f666c8bb. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 8 | 0 | 0 | 24.959 |
| [Candidates](package/byte-check.json) | 0 | 8 | 0 | 0 | 25.236 |
| [Focused controls](controls/byte-check.json) | 32 | 0 | 0 | 0 | 13.011 |

32 of 40 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects an apply_last instruction. One worker per list. Source and output directories were separate. The parent baseline is the preceding package on this same list. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 348 to 352 of 896. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. Four lifted functions now match their reference instructions. The four enclosing functions still differ. The diagnostic includes 37 generated-only keys outside the reference denominator.

Track positional arguments and tuple matches along the path to a dynamic call closure. For each match, assign field origins in reverse order as in new_vars. Do not mix bindings from sibling case arms, enter a nested function or reorder an incomplete or ambiguous set of origins. Use the same order at the producer and the lifted entry.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 47/47 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent ordered fields by the current register layout. This changed the lifted swaps and the captured environment together. A separate oracle fixture varies names and tuple widths.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture checks a positional argument and tuple-bound callback, a branch-specific tuple match, a failure alternative and a direct capture with no tuple. Separate VMs loaded all eight release pairs. Public calls verify argument order for tls_socket, megaco and mnesia_index. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
