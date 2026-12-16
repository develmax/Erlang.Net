# Part 2467 — Build terminal products from live fields without extra stack roots

Base dbcdc2cac1489b5e02776def7ececa3ac9ffc735. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 73a3b6405196ae9d28b7a2a28c9c9d157f6eae1195c70f550028e9e815c31206. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 17.136 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 17.985 |
| [Focused controls](controls/byte-check.json) | 139 | 0 | 0 | 0 | 205.121 |

141 of 163 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects functions with tuple and list construction plus a checked tail call, short tuple catch handlers or list extraction and swaps. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 424 to 427 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). add_default_callbacks/1, decode_msg/1 and decode_options/1 now match in the normalized comparison.

Keep the caught reason in X1 and retain the original trace for unmatched exceptions. Plan record fields from source constants and the checked projection. Place the pair frame after both list tests, move the first call result into the expired tail slot and build the pair after recursion.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 30/30 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained extra slots over tuple construction, catch handling and a two-cell list step. The initial oracle probe assumed mixed-case option values. The pinned source reuses the last conversion mode, so the [original failure](initial/oracle.log) is preserved and the corrected probe checks lowercase output.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks success, rethrow, mismatched records, append failure, odd lists, improper tails and effect order. Windows ERTS checks configuration defaults, option acknowledgements and decoder errors. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
