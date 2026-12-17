# Part 2505 — Hoist shared tagged fields before allocating the continuing call frame

Base 5a940ccf60b7037a7a7b97b29d794f3acc297ee5. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1a7a0abe5d38691c60d71475a09b6bf2fddc00871f7b9013cee526675b8a06d7. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 18.358 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.81 |
| [Focused controls](controls/byte-check.json) | 143 | 0 | 0 | 0 | 113.675 |

147 of 167 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a tag test, projections and both framed and unframed external tails. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 482 to 484 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. send_final_chunk/3 send_chunk/3 now match in the normalized comparison.

Match the common tag and width once. Require distinct bindings and identical positional projections in each call. Check the discriminator and flag while the common fields remain in X. Only the nested call arm saves the fields across the producer. Keep a direct unframed fallback and use the existing parallel move scheduler for overlapping arguments.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 95/95 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained the entire record, repeated the fallback reads and allocated before the two literal checks.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls cover both decisions, an invalid tag and repeated bindings. Loopback socket probes verify the chunk terminator and closure on two disabled paths. A direct nested call and a single-use binding share this path, including the empty binary and nil fast paths and forwarding the original value on rejection. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
