# Part 2377 — Place a frame after a returning test on a BIF result

Base 5c7f8a0aff36eac3e53a48faf837e61098fd95c8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 06de1963568dc54286585409028197b40f1458fe131c7b22843af5c224231c7b. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 28.366 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 25.508 |
| [Focused controls](controls/byte-check.json) | 10 | 0 | 0 | 0 | 24.225 |

51 of 58 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects an initial binary BIF with an allocation and an equality or nil test in the same function. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1543 to 1544 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). diameter_capx:bcaps/2 now returns directly on the unchanged path and preserves the two saved values only on conversion.

EntryFramePlacement keeps the raising BIF ahead of the test. Only the continuation allocates and saves live inputs when the other edge returns a saved value directly. A second incoming edge prevents the move.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 47/47 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated before the equality guard. The first implementation moved the frame too early in the compiler pipeline. All 47 focused tests and 10 controls passed, but the [intermediate instructions](initial/initial-order/package/diameter_capx.gen) reversed the saved slots. The [added regression](initial/order-focused.json) failed there. Running the projection rewrite after physical ordering preserves the original assignment. The first control query used unqualified opcode names and selected no modules. The corrected query uses the structured test and BIF opcodes and checks their position.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks reversed arguments, the unchanged value, conversion, invalid indexes and catch behavior. The public binary_caps/1 check exercises both paths and badarg. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
