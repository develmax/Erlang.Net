# Part 2469 — Reuse tuple storage after its last projection in ordered list construction

Base a9c5d436c0f864483b7c1d511daf565c921e8216. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 850b2d85fb0507d554bf5056fded55f0b764b1e0327bcaec00993eb6d5819a8a. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 17.283 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 17.148 |
| [Focused controls](controls/byte-check.json) | 126 | 0 | 0 | 0 | 178.485 |

128 of 150 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple arity selection with field extraction and list construction. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 429 to 430 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). host_to_string/1 now matches in the normalized comparison.

Dispatch on tuple width before allocating a frame. Pass projected fields through ordinary unary calls in source order. Keep the tuple in one stack slot, reuse it for the penultimate result and build the list from right to left. Correct the matching pass name in the shared key guard comment.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 77/77 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated for the widest tuple before dispatch and kept an extra live slot across field calls. The [first build](initial/failed-compile.log) found a nested type name collision (CS0102, CS8863). The list plan now has a distinct name.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks permuted fields, observable call order, interrupted evaluation, malformed tuples, list identity and a frame-free row. Windows ERTS checks both address widths, zero fields, improper lists and unmatched tuple sizes. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
