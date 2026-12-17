# Part 2381 — Share tuple payload tests and preserve fallback terms

Base 836ea3a4ef48798026d2a8c4c33e1547bdd98ecf. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 4e14d551a75b262410b52ea5e6910f3ae763a828237a1f885ab7408213c739c8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 22.862 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 22.961 |
| [Focused controls](controls/byte-check.json) | 43 | 0 | 0 | 0 | 325.168 |

84 of 91 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects multiple select_val and a tuple projection with either a tagged test and two case errors or an arity test with call_last and put_tuple2. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1553 to 1555 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). pubkey_os_cacerts:dir_or_file/1 and load/0 now agree.

The case emitter checks for unique disjoint payloads after a common tuple tag. It orders a second selection by Erlang term order and preserves the input until the discriminator succeeds. For a nested record it tests the shape once and shares return labels with an exhaustive field fallback. Duplicate keys, bindings or guards retain the previous path.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 66/66 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent repeated a tagged tuple test and emitted sequential comparisons. The [isolated host](initial/failed-parent-test-build.log) initially lacked Erlang.Runtime.dll. It was rebuilt with the same local dependency set. The first filter used bare test names and selected nothing. The final filter uses the opcode reader test tuples. The initial compiler and host used linked sources while the previous controls finished. After [an extra epilogue](initial/initial-order/package/differences.tsv) moved the identity return past the error paths, the emitter reused the identity arm for shared returns. An [intermediate retry](initial/second-order/package/differences.tsv) retained a trailing deallocation after case_end. The [first propagation](initial/third-order/package/differences.tsv) missed the prepared call path. Propagating terminal control transfer to that caller removed the redundant epilogue. The layout tool also corrected indentation. Final builds used repository sources directly.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers a shared record, rejected shapes, separate inner and outer case_clause errors, conditional results, distinct call arms and unmatched payloads. Public load/1 checks missing, non-certificate and directory paths. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
