# Part 2449 — Restore tail calls for proven constant list effect continuations

Base 5793367603fcf858950e934f0ae7d9810df2daf3. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9ae2bca5b7bd28d71a83fc25757bb1389f7a88a8f7b8d3e703a3c857626cd4b3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 21.82 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 21.813 |
| [Focused controls](controls/byte-check.json) | 6 | 0 | 0 | 0 | 6.521 |

6 of 30 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects atom and nonempty list tests with frame trimming and local tail calls. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 399 to 400 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). change_pattern/1 now matches in the normalized comparison.

Check all normal returns of the final local callee against the continuation atom. Exclude proven raising BIFs from the return set. Preserve pair arguments for function clause errors, reassemble them only for the recursive conversion and pass both effect branches to the saved call planner for last-use trimming.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 43/43 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated a frame before the mode tests and did not recover tail calls across the common success continuation.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Both images check effect ordering and exceptions, improper and empty lists, a variable return that cannot replace the continuation, and malformed input. Exercise tracing activation, clearing, recursion and bad patterns on separate ERTS instances. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
