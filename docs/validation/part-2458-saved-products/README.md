# Part 2458 — Share the result slot with an exhausted selector input

Base 45e68ae691c64a2ccc8042ca22041f43fd2cf60a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 7fc57a6d0f4bd45aca92373c5f4d1ae9f0ed0cbe368736a8fe23f22b4c0e5c6b. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 17.206 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 17.197 |
| [Focused controls](controls/byte-check.json) | 172 | 0 | 0 | 0 | 296.413 |

173 of 196 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects functions containing swap, put_list, put_tuple2 and call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 412 to 413 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). wrap_utype/3 now matches in the normalized comparison.

Model a saved call result as a resident Y operand in the product scheduler. Exchange the selector input with the producer result and allocate independent result products in X registers only after the conversion. Refuse schedules that still read the old input.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 52/52 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent reserved two slots and copied independent products to the stack.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks both outputs, evaluation order before badarg and the use of the original key in a related branch. Windows ERTS exercises named and unnamed arguments and tuple XML construction. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
