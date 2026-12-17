# Part 2395 — Share guarded map projections through receive fallback and tail calls

Base 85b45bff014cdb3e68a181c13c349126c94a6cc1. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 762e690f2c6b70b0c521d403951387f6a700a8685b491de272160482d20c323c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 43 | 5 | 0 | 0 | 17.91 |
| [Candidates](package/byte-check.json) | 43 | 5 | 0 | 0 | 18.42 |
| [Focused controls](controls/byte-check.json) | 7 | 0 | 0 | 0 | 5.069 |

50 of 55 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects receive with map fields or three map projections and a local tail call with a frame. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1579 to 1580 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). loop/2 now agrees.

Reuse the map guard planner in function clauses and receive rows. Branch on the shared projection before testing optional keys, remove messages after acceptance and preserve the new mode in a slot released by the old one.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 25/25 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent repeated map tests and kept separate projections alive through the receive. The [first comparison](initial/initial-package/differences.tsv) retained the parent code because the final cleanup was an auto-imported unlink. Check BIF resolution before allowing that effect.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks the guarded and general message paths, missing fields, malformed messages, accumulation order, mode handoff and termination. Public calls cover three log shapes and the handler lifecycle. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
