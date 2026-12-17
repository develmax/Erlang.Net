# Part 2495 — Construct constant suffixes after captured list recursion

Base 637a8fd685d62890e6eb1c12fd00603285175e00. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a05d048814010f9b0eef9b8b003b64b606cc70255ba223c9bd03010e4c3fda44. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.44 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 19.972 |
| [Focused controls](controls/byte-check.json) | 165 | 0 | 0 | 0 | 236.133 |

169 of 189 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects list extraction, trim, local call and cons. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 471 to 473 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. '-do_filter_contents/4-lc$^0/1-0-'/2 '-do_filter_contents/4-lc$^1/1-1-'/2 now match in the normalized comparison.

Retain the mapped call and its errors before advancing to the next cell. When only a closed suffix remains, reuse the two-root captured mapper and its one-slot trim. Construct both cons cells together after recursion using the literal derived from the list tail.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 80/80 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent constructed the inner list before the recursive call and allocated an extra root to preserve it.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS checks verify ordering, empty input, an improper generator after an effect and a dynamic tail that needs a separate capture. The public probe exercises the event filter. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
