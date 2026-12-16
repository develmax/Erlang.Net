# Part 2491 — Split consumed stack arguments at returning calls in separate branches

Base 45795ef4ce7a626618af1d3b077450546eb62df9. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 7deba5ce54e42f338a9c5a9995aa058f6460595d8467393a72c7c0af22f86433. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.327 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.009 |
| [Focused controls](controls/byte-check.json) | 145 | 0 | 0 | 0 | 102.046 |

149 of 169 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects allocation, trim, deallocation, at least two calls and an exchange or ordered comparison. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 465 to 467 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. find/1 format/3 now match in the normalized comparison.

Follow the owning frame through complete trims. Reuse the call trim recipe after a result exchange consumes the lower slot, remap the retained root and reduce the final trim. In single-root effect arms keep the last Y0 read before the trim and sink independent literal X0 setup past it, only with a frame-free return value.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 44/44 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a dead slot across the final call of each range branch and delayed the entire release when a later complete trim followed an exchange.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The synthetic fixture exercises both return paths, argument evaluation, the surviving result after an exchange, and a negative where the returned value remains live. Windows ERTS checks demo callbacks without opening a window. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
