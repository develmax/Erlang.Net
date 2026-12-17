# Part 2482 — Reuse the consumed generator register on both filtered edges

Base c826eb936e6cf5515f9e9c067cc3ce67f5ed4dfe. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 4928ecc21bc49d4229ad2c67644a7ef0071b768ab2ecf08ec36dec75484fd507. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 16.708 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.602 |
| [Focused controls](controls/byte-check.json) | 222 | 0 | 0 | 0 | 240.539 |

226 of 246 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects list extraction, a nonempty test and a tail call. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 455 to 456 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). '-insert_notifs/2-lc$^0/1-0-'/1 now matches in the normalized comparison.

Reuse the input register for the tail if the last cons clause has an unconditional head and tail and all other arguments bind independently. A generated non-cons failure is reached before extraction. Preserve the original value for that error path. This also reduces the live range in the menu item comprehension.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 73/73 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a scratch tail across the filter and moved it back on both edges.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture exercises accepted and rejected rows, captured lists, guards, callbacks and malformed input. Windows ERTS generates a header from the installed SNMPv2 MIB and checks the notification section. The debugger checks exercise text conversion and invalid input without opening a window. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
