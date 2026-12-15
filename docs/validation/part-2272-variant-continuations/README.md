# Part 2272 — Disjoint variant frames and protected updates

Base 718fd4eb5018a4b8169891af45711c08d2fae5d1. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 07475072e560bbcaf1f9e83ffbd0166877a99f754519855522ca740e2494cf63. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 19.704 |
| [Candidates](package/byte-check.json) | 32 | 16 | 0 | 0 | 26.582 |
| [Controls](controls/byte-check.json) | 252 | 0 | 0 | 0 | 51.261 |
| [Additional controls](remaining/byte-check.json) | 24 | 0 | 0 | 0 | 5.216 |

Direct byte checks confirm 308 of 324 files. Only eunit_server.beam gained, 15148 bytes, SHA-256 d0b6a7b5759cde77f5f447fdab93db46bf8474787d196d4cd51e93754e415dee. No loss. Selected previous disassemblies below 260000 bytes with select_tuple_arity and local calls, or try_case or catch_end, then supplemented the original 12, three additional controls and the original 48 without duplicates. prim_eval uses assembly input. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately. No complete corpus claim.

[Normalized functions](delta.json) rose from 1340 to 1341 of 1649. eunit_server gained server_command/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on uniform entry allocation, arm selection and exceptions. [First build](initial/first/package/delta.json) left one extra line in the cold record failure. [Second](initial/second/package/delta.json) retained a duplicate after func_info in functions without handlers and dropped locations in continuations still subject to movement. It reached 24/48 and 232/252 and failed [beam_map_emit_probe](initial/second/focused-single.log). [Third](initial/third/controls/report.json) reached 32/48 and 250/252 but dropped two ordinary call locations after block operations. Preserve incoming scope within all blocks. Compare incoming label scope sets per beam_jump only across adjacent final exception blocks, preserving execution markers. [Selected tests](combined-tests.json) passed 306/306. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server with valid and invalid regular expressions, tagged alternatives, branch effects, reference creation, catch and rethrow, malformed input, unmatched cases and the fallback reply. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
