# Part 2379 — Keep guard failures outside protected calls and clear consumed callback roots

Base 243526a066b42f3c0f3e1978a44728147e3839c6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 278ba0327a91377e8de32e537b019ab79dad2d79758e9bc7ae047685318bef13. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 22.378 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 21.607 |
| [Focused controls](controls/byte-check.json) | 19 | 0 | 0 | 0 | 9.996 |

60 of 67 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects try_case together with make_fun3 or both list and binary tests. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1546 to 1548 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). pubkey_os_cacerts:load_from_file/1 and decode_result/1 now agree.

ClosedTryTupleDispatch places type alternatives outside the protected region, delays match failures and allocates the exception tag on the successful guard edge. A closed callback is prepared with the frame and its root is cleared before the fold.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 28/28 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated before the disjunction and kept unnecessary roots through the protected calls.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks both guard alternatives, rejected types, mismatched results, a raised exception and a callback failure. Public load/1 covers empty input, a missing file and a non-certificate file through string and binary paths. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
