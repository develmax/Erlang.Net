# Part 2508 — Allocate masked list operands over call and integer lifetimes

Base 4fd20d414b229be45c4ac57c3d72f093b626261e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d360ffdee4a24d8a0ed7e3b810d7e3e4a20c641e369f6265419f02e49171c9c5. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.096 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 23.468 |
| [Focused controls](controls/byte-check.json) | 41 | 0 | 0 | 0 | 143.65 |

45 of 65 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a bitwise AND and list construction in one function. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 486 to 488 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. get_aes_salt/0 get_des_salt/0 now match in the normalized comparison.

Plan call results in evaluation order. Only values crossing later calls receive reversed stack slots. Keep the final producer in X0 until its last read and propagate integer facts only after a successful shift or mask. Compute the live count at each GC point and build the list from right to left reusing expired operands.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 40/40 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent put eight intermediate values in the frame and lost integer evidence on subsequent reads. The initial reference-only probe expected both encryption operations to succeed. Its original failure is retained. The corrected probe explicitly checks both projection values and the actual public results.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The local fixture checks two producer orders, a retained unmasked source, a negative input and badarith. In isolated ERTS VMs, local return traces verify the two private projections reached via generate_outgoing_msg/5. Both AES messages decoded with the expected parameters. Both DES attempts reached the correct projected bytes and returned encryptionError. DES encryption success is not claimed. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
