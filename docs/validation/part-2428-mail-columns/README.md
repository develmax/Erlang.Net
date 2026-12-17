# Part 2428 — Retain the receive message across failed element guards

Base b0a32f578a98edfb5c3e48c6e7303c037a7e0454. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 00f57694db881993215fe8f04859e6b6ce4c06d636b2670b32be3437da6912a8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 17.799 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 17.515 |
| [Focused controls](controls/byte-check.json) | 21 | 0 | 0 | 0 | 6.737 |

68 of 69 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects receive loop, trim, removal and wait. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1632 to 1635 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). init_loop/4 start_it/2 terminate_loop/2 now matches in the normalized comparison.

Build the spawn argument list before spilling the fresh reference. Infer pid and reference only from nonescaping entrances. Preserve X0 through the first guard and reclaim the state slot at the catch-all update.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled self during list construction and copied the receive cursor onto the stack.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Exercise a spawned reply, failed element test, state replacement, forwarded message and stop. Independently load both application_master images and call get_child/1 and stop/1 with a responding and a dead process. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
