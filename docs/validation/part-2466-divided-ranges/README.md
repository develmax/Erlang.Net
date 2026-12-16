# Part 2466 — Split bounded quotient and remainder values before reassociating integer offsets

Base 2b390b2ecb428be45166b3b5ebb3a20c25845716. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 cf01ccef7a02615589c9fb4184506232028058f47cc0be3b718c3236c5b2bb30. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 22.337 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 17.136 |
| [Focused controls](controls/byte-check.json) | 4 | 0 | 0 | 0 | 71.481 |

6 of 28 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects short functions containing inclusive bounds and addition, or masks with calls and shifts, division or remainder. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 422 to 424 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). code_character/1 and int16_to_hex/1 now match in the normalized comparison.

Place the frame after the first shift succeeds. Keep the masked inputs live until their last division or remainder and reuse the vacated slots for earlier call results. Join successful quotient and remainder bounds over nonnegative masks. Refine both branches of a strict integer test before combining constant offsets. Preserve the operation order on open numeric domains and reject indirect callers.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 19/19 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The original output had an untyped comparison and emitted a second arithmetic instruction on the upper branch.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture sweeps 4098 inputs, two masks, two divisors, open and escaped functions, negative and floating values and arithmetic failure. Windows ERTS formats eight-field host values including alphabetic digits and zero fields. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
