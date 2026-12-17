# Part 2427 — Prove fold pair results and delay membership projections

Base 5526ac3eabefa5d1ceca5b5be87d03c77e9b0375. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 efc358b3fbc2c99567abdbcfc138807d8f6059f542957a99ff93297a19d0b014. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 46 | 2 | 0 | 0 | 17.394 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 17.799 |
| [Focused controls](controls/byte-check.json) | 9 | 0 | 0 | 0 | 8.423 |

56 of 57 whole files agree. New whole-file match for diameter_capx.beam, 15836 bytes, SHA-256 ee5f27edf85c32b95cb8e69c3bb397963e3c0c81d5fef4b9135ed5b9e5ffa32b. No file losses. The [control filter](controls.eval.txt) selects map extraction, trim, swap and tuple construction. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1629 to 1632 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). ca/4 mk_caps/2 set_cap/2 now matches in the normalized comparison.

Use the same tuple result analysis for every callback exit and check the fold seed. Preserve the potentially failing tail conversion. Test map membership before allocating the frame. Use boolean knowledge from lists:member/2 and require the local return tag proof before moving a projected field past a join.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent lost the accumulator shape across the fold, allocated before map rejection and repeated a proven tag check.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Compare make_caps/2 with both a successful update and duplicate key failure. Exercise build_CER/2 with both RFC dictionaries and round-trip the request and answer through recv_CER/3 and recv_CEA/3. Independent checks include a non-map input, numeric equality, missing rows and an empty tuple. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
