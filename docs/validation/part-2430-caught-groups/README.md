# Part 2430 — Keep caught products live through callback dispatch

Base f6cab5c879416317b30108f0ab5061c77cb968ad. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a520f4064050b329cdfe9160e3b88c111c775228e743e455456869218bdbacbb. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 16.775 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 17.317 |
| [Focused controls](controls/byte-check.json) | 1 | 0 | 0 | 0 | 3.922 |

48 of 49 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects catch_end, arity selection, tuple projection and dynamic apply. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1636 to 1639 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). start_it_new/7 start_supervisor/3 start_the_app/5 now matches in the normalized comparison.

Split the tuple column by arity before dispatching on the tag. Preserve X0 for the fallback. Reuse an unchanged result after a successful callback and guard by arity alone only when every normal producer exit proves the tag at that arity. Use the retired catch slot across the notification.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent duplicated projections, rebuilt an unchanged tuple and retained all parameters through the notification. The first build reported CS0102 and CS8863 for a conflicting nested record name. Renamed that arm descriptor.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Exercise two tuple arities, a thrown exit, unexpected return, linked callback success, cleanup and both notification paths. Separately check get_child/1 and stop/1 in fresh VMs. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
