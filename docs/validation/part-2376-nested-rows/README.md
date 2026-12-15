# Part 2376 — Lift nested tuple generators in callbacks

Base 0272a595934414d8f5c10fce66dac07986a2d250. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f65180ad4aef5a77d74aa1f6c4b603c616e74a09c1f36c2d71dc4cf310caf04d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 24.9 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 28.366 |
| [Focused controls](controls/byte-check.json) | 56 | 0 | 0 | 0 | 159.987 |

97 of 104 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects make_fun3 and two or more list comprehension helpers in the module. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1540 to 1543 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). Both traversal functions and the callback of ct_conn_log_h:terminate/2 now agree.

NestedListGenerators extracts relaxed tuple generators in a callback. The outer traversal passes its tail to the inner traversal. Both tails survive the mapping call. The result takes a vacated slot before the recursive call.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 39/39 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. An initial [Roslyn build](initial/failed-compile.log) exhausted memory. An auxiliary PowerShell pipeline also reported OutOfMemoryException. The first reduced-parallelism session ended before emitting the assembly. The successful build used two processors, workstation GC and DOTNET_GCConserveMemory=7. A preliminary pin audit incorrectly expected every JSON record to include Bytes. The final audit reconstructs each file byte for byte from its prior content and declared fields.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Generator mismatches skip rows. Improper inputs still raise bad_generator and strict mismatches still raise badmatch. The public terminate/2 check closes two open file handles and rejects an improper list. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
