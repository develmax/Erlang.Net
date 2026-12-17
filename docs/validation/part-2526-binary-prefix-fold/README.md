# Part 2526 — Share binary prefix tests and keep the original failure operand

Base 1722ba40f54329a6998c11ef0009ba1d7d0e4f0a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 45d4235b220ef9adb7cbe161da39908fc914cbb3f04e90e38aac70e28f605686. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 3 | 0 | 0 | 148.011 |
| [Candidates](package/byte-check.json) | 0 | 3 | 0 | 0 | 127.842 |
| [Focused controls](controls/byte-check.json) | 4 | 0 | 0 | 0 | 50.953 |

4 of 7 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a bit_size BIF, band and allocation in one function. One candidate worker and one control worker. Source and output directories were separate. Parent comparison and reference disassembly were reused. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 773 to 802 of 1656. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. Across the three modules 115 functions changed. The 29 open inputs now agree. The other 86 still need a bitstring proof before bit_size. The negative open/2 fixture retains the match error and still differs in instructions.

Recognize a complete chain of leading bits after a dynamic padding skip. Check bit_size before frame allocation on open input. Consume the shared cursor once. Preserve the source in X0 up to the final size check and save only the length and returned tail across calls. Require pair returns on all nonrecursive exits and fall back for an unproven consumer.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 37/37 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent used 17 slots for the isolated loop and repeated the skip. The oracle uses two slots.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. Paired ERTS runs cover an empty list, padding, a two-byte length, a 16384-element fragment and truncated input. The public calls exercise dec_StatisticsDescriptor, dec_TerminationIDList and dec_Value. The isolated fixture includes a consumer with a non-pair exit. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
