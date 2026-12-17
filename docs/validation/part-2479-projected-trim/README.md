# Part 2479 — Retire a cleared frame before projecting a checked call result

Base 0d7542f714474bed1a2773075d73b446e384209f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 758da9e34ecb41774a019d95eafe2c06da7fd18e4e2dcc56c262fea1e33ea305. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 16.876 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 19.808 |
| [Focused controls](controls/byte-check.json) | 87 | 0 | 0 | 0 | 19.036 |

91 of 111 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects frame trimming and a checked tuple projection with a badmatch exit. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 451 to 452 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). footer/2 now matches in the normalized comparison.

Reuse the existing frame ownership and badmatch proofs. A single cleared slot can be retired at its final argument use if its next value is only copied from a tuple field into X0 and the existing trim discards it immediately. Preserve the full result on match failure.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 40/40 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained the slot through two calls, then stored a checked field into it immediately before its final load and trim.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks the positive and negative arms, a result retained over the next call, invalid input and a failing match. Windows ERTS checks public HTTP callback paths without opening a network connection. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
