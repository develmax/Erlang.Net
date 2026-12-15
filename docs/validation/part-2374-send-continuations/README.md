# Part 2374 — Live send arguments and timed replies

Base 9ca88db1726d13e6c8768b8b6fa6707bd5b0c7b6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 8fd906b857ef6a153189e44a40b6ae3421b122aeb0f0d932f798e3a1dc038099. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2373](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 20.675 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 22.624 |
| [Focused controls](controls/byte-check.json) | 21 | 0 | 0 | 0 | 8.252 |

62 of 69 whole files agree. No file gains or losses. The [controls](affected.txt) include a send, tuple construction and either a timed wait or combined heap allocation. One worker per list, serial execution. Source and output directories were separate. Only reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1536 to 1538 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). In application_master, start_type/0 keeps the recipient in X0 and projects a matched reply before removal. terminate_child_i/2 preserves the tail arguments in reversed Y order and constructs the message directly in X1.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) check computed recipient liveness, message construction, reverse saves and a bound reply field. The same test host ran against each compiler. 23/23 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS](native/package-native.json) covers delivery, argument permutation, timeouts, rejection of a mismatched reply and badarg. [Public calls](native/public/results.json) exercise start_type/0 with a temporary group leader in isolated VMs. [Loading](native/smoke.json) is separate. The private shutdown path was not run. Full regression and uncached corpus acceptance are pending.
