# Part 2373 — Tuple projections across sends

Base d7bef4a31a96e671788ff898984352224d351cb8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ccb6d56ae3c620ccf176fc2747a0afdfcd4a6351895faba8c22c8dda7ce4322d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2372](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 32.38 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 20.675 |
| [Focused controls](controls/byte-check.json) | 28 | 0 | 0 | 0 | 11.744 |

69 of 76 whole files agree. No file gains or losses. The [controls](affected.txt) include a send, tuple construction and either a trim or value selection. One worker per list, serial execution. Source and output directories were separate. Only reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1535 to 1536 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). In erts_code_purger, do_test_purge/5 now matches. Both arms save only the recipient and reference. The result replaces the dead recipient and the state field stays in the tuple until send returns.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) check branch frame widths, delayed extraction of state and a producer which can return an atom. The same test host ran against each compiler. 27/27 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS](native/package-native.json) covers delivery on both arms, fallback, badmatch, effects before send and badarg. [Public calls](native/public/results.json) exercise purge and soft_purge of an absent module in isolated VMs. [Loading](native/smoke.json) is separate. No active code was purged. The private request dispatcher is exercised through a synthetic protocol. Full regression and uncached corpus acceptance are pending.
