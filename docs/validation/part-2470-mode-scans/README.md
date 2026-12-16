# Part 2470 — Keep a binary cursor through a closed fold with repeating modes

Base a82b16c3156e9f88f383dabbd80fa918b1541e76. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 3e4afa5fc1040e832d058c280f0c9c66c5aa30b8d55e8aab04cb9dc6bbf3bc05. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 17.148 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 17.76 |
| [Focused controls](controls/byte-check.json) | 33 | 0 | 0 | 0 | 133.879 |

35 of 57 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects binary context scans with list construction, or short list recursions with swaps and nil branches. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 430 to 432 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). decode_string/3 do_decode_strings/3 now match in the normalized comparison.

Prove the two private recursions from guarded binary inputs and constant nonempty mode lists. Preserve the final mode when the list tail is empty. Narrow the nonzero byte on both bounds and materialize the suffix after the terminal call. Use the existing throw analysis to retain observable stacks.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 15/15 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent materialized the suffix every iteration and reserved four and five slots ahead of the terminal tests.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks distinct byte intervals, repeated and empty items, missing delimiters, and an exported caller with invalid mode, empty list and partial byte. Windows ERTS checks requests, options, case conversion, errors and truncated data. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
