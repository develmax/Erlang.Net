# Part 2493 — Keep the surviving root across dynamic apply argument exchanges

Base 4b1181999830c0dbea27620ee0be8682aef23293. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 5d43d85ea0b26d7d16376e7974952598d1e841ae1fe09f1afb57f22b34cc6793. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.498 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 19.088 |
| [Focused controls](controls/byte-check.json) | 208 | 0 | 0 | 0 | 39.554 |

212 of 232 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a dynamic apply, allocation and deallocation in the same function. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 469 to 470 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. add_page/4 now matches in the normalized comparison.

Read the linear two-root frame and distinguish the retained dynamic result from the retained input. Close the parallel copy after independent arguments, then remap the surviving slot through a one-root trim. Charge the extra relocation only on a non-pure call.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 108/108 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent stored the apply result over a consumed input, reloaded it from the frame, and kept both slots through the final call.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired Windows ERTS checks captured the arguments and return value of each variant and confirmed undef precedes the second effect. The cdv_wx probe exercised callback handling without opening a window. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
