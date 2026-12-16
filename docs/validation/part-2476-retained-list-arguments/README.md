# Part 2476 — Resolve live X copies before scheduling constructed call arguments

Base 4ea329b7d580fff00a0e0cbd45fb6bd221af9d5e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 aa4b9db50d476321ead253db0cb2c595f02157104d38b3e8de75e802e57de223. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.295 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 25.373 |
| [Focused controls](controls/byte-check.json) | 67 | 0 | 0 | 0 | 16.083 |

71 of 91 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a saved input followed by list construction and moves or a saved result followed by a pool literal. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 445 to 448 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). handle_call/3 handle_info/2 '-init/1-fun-4-'/1 now match in the normalized comparison.

Treat pool literals like immediate constants when checking that a call result remains live in X0. Forward a retained X copy before its literal overwrite. Assign a cons directly to its outgoing position when the displaced value has an intact frame copy, the temporary lies outside the call arguments and the old register has no other readers.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 77/77 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent reloaded a saved result after moving a literal into another register and used a temporary beyond the argument range. The [fixture guard](initial/fixture-guard.log) found an existing test method with the proposed name. The new method uses a distinct name.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks call results, list construction and an overwritten X0 that must be reloaded after a call. Windows ERTS checks exit messages and error stacks on invalid state without starting the GUI. Paired calls also check cdv_wx attribute access, sudoku_gui callback results and tls_handshake argument rejection. No GUI or network was started. Five additional functions lost redundant moves but still differ. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
