# Part 2386 — Keep a selected product across an independent callback

Base b91f1bf85be0387c54a6d46cd0d5b86a48a49ea9. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 adfd98c9f7d24e1de9978a9467133e56488a75a002ed0cd1dbdc32045b40ba56. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 42 | 6 | 0 | 0 | 18.384 |
| [Candidates](package/byte-check.json) | 42 | 6 | 0 | 0 | 21.806 |
| [Focused controls](controls/byte-check.json) | 64 | 0 | 0 | 0 | 94.465 |

106 of 112 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects select_val, trim, call, put_tuple2, get_tuple_element and case_end within one function. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1563 to 1565 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). Both do_test_hard_purge/4 and do_test_soft_purge/4 agree.

Keep a selector in its saved slot across an effect. Reuse the projected result after the next call only when every producer returns a pair. Separate the branch that consumes a field from the branch that checks a literal and then uses both fields. Trim each path at the last use.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 28/28 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent reloaded the selector and checked the known pair at runtime. It retained extra slots across calls.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks an invalid selector, a mismatched closing result, the effects on the early path and both successful consumers. The isolated preloaded module smoke covers a nonexistent module, invalid arguments and a pending lambda. It does not force a purge of an active process. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
