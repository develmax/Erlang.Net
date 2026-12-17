# Part 2453 — Share tuple exclusions with the accumulator membership continuation

Base 96205b96013514b8d049010d28d5b0678a602404. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 355bd032311af56931c9b82d921448b981b346efa1b94bddc08ae5e00354c33f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 20.922 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 23.992 |
| [Focused controls](controls/byte-check.json) | 8 | 0 | 0 | 0 | 9.719 |

9 of 32 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects direct calls to lists keymember/3. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 403 to 404 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). '-init/3-fun-0-'/2 now matches in the normalized comparison.

Factor disjoint constant keys under the same tuple and arity test. Reuse the projected key and save only the tuple and accumulator across the membership call. Rejoin the unmodified result on excluded tags or a shape mismatch.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 24/24 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent emitted separate tuple tests and reloaded a projected field through the stack.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Both images test duplicate keys, numeric equality, malformed rows, excluded keys, bad accumulators, a named function and a closure. ERTS return tracing on a local-only unsupported connection type checks all callback results without making a connection. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
