# Part 2361 — Live arguments across retry branches

Base fd71033c55075d980144b8cf358b40e3aa63366b. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 5db3628f467b34f15834e92d02ea4c92a56db4e6cc4cb7e9b6249fd7d50c1ca8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2360](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 27.133 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 27.635 |
| [Focused controls](controls/byte-check.json) | 5 | 0 | 0 | 0 | 30.149 |

45 of 53 whole files agree. No file gains or losses within this scope. The selector found beam_clean and ssh_tcpip_forward_acceptor. Three additional controls repeat the previous binary projection scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1513 to 1515 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ram_file, read/2 and write/2 match. No earlier matches were lost. The reply_paths fixture covers a retry following an effect and a counterexample with a third tag and a singleton tuple. See the independent [assembly](native/fixture-reference/reply_paths.S) and [direct output](native/package/reply_paths.gen).

The [parent failure](initial/parent-focused.json) checks the retry frame and operand lifetimes. A complete return-set proof can establish a pair after is_tuple even with a possible empty list. Additional tags or incompatible tuple arities invalidate the fast path. The unsafe_pull/2 counterexample retains a different instruction sequence but returns the same tested values. The [selected tests](combined-tests.json) passed 48/48. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise integer boundaries, tagged replies, a transient failure, permanent failure and a third tag. The [parent](initial/parent-expanded/results.json) and [package](native/public/results.json) open a RAM file, exercise advice and allocation, reject out-of-range positions and lengths, write and read binary data, check EOF and retrieve the contents. Transient failure is synthetic. No actual allocation failure was induced. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
