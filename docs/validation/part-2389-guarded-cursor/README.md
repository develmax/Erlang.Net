# Part 2389 — Move cursor tests before allocation and retain guarded boolean selectors

Base 76f98737fab89f971b7e3fa7a971c51c2b6032bc. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 2c998d32668556cf63c6ebff3e2ab53702d60f350f6998148a070fb6b88cb6d0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 42 | 6 | 0 | 0 | 21.871 |
| [Candidates](package/byte-check.json) | 42 | 6 | 0 | 0 | 18.401 |
| [Focused controls](controls/byte-check.json) | 25 | 0 | 0 | 0 | 143.208 |

67 of 73 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects an ordered test with projection, case failure and local tail recursion or a trimmed selection with swap and badmatch. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1570 to 1572 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). do_finish_after_on_load/3 and cpc_make_requests/4 now agree.

Use closed private inputs and dominating boolean guards to preserve the selector across a call. Delay allocation until after the cursor and bound tests, retain guard failure edges and trim saved arguments before the final effect.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 13/13 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent reloaded the selector and allocated before the bound test.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks early return, success and badmatch, nonboolean cases, variable bounds, cursor exhaustion and unknown replies. The preloaded smoke checks a missing module, invalid arguments and a pending lambda. It does not force a purge of an active process. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
