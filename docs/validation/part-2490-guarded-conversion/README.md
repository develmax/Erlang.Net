# Part 2490 — Split guard tails from a protected conversion frame

Base 926b91a27d98c539fe413c52be722f6fd9c142ab. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9d54861f0c3000d6f5aafe4097463b2d075f15c9f31bf50e69b26d959522cf83. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 19.764 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.327 |
| [Focused controls](controls/byte-check.json) | 10 | 0 | 0 | 0 | 32.094 |

14 of 34 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects try, a nonempty-list test and a frameless external tail in one function. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 464 to 465 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. to_string/1 now matches in the normalized comparison.

Follow only sole forward failure edges, preserve the unmodified argument across guards and use it to return nil on a proven empty path. Narrow the list check only after nil has failed. Place the two roots at protected entry and keep the handler inside. Restore one live X root on the separate list construction and emit the default tail without a frame.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 168/168 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The first preview kept 464/679, checking for a zero atom instead of the decoded Nil operand in two places. Corrected both reads before repeating the comparison. The parent acquired the protected frame before disjoint guards and kept it even on the empty return and default tail.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Windows ERTS exercised integer, atom, empty, nonempty, conversion failure and default paths. The fixture checks that removing the empty arm does not narrow the list guard. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
