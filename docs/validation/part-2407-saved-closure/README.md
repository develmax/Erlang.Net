# Part 2407 — Keep only the captured closure across the input call

Base a2d87b4241d721ea921ec37bc7cf5519a10ae9a3. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1aeeae2977345e11bccf1f0fe8d5f2394da43d6439b8baa50e41baef81e40a0d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 44 | 4 | 0 | 0 | 17.861 |
| [Candidates](package/byte-check.json) | 44 | 4 | 0 | 0 | 17.269 |
| [Focused controls](controls/byte-check.json) | 3 | 0 | 0 | 0 | 4.481 |

47 of 51 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects closure creation, heap allocation, a local call, trim and a local tail call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1598 to 1599 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). make/3 now agrees.

Keep the captured function in the only live stack slot across input evaluation. Recreate the literal seed at the consuming call and drop the stack before the outer tail call.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 15/15 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a literal list seed across a call and allocated an extra slot.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks captured values, empty input, ordering and exceptions. Public calls exercise parsing and flattening with and without inheritance. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
