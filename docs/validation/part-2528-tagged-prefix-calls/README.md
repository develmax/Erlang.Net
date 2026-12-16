# Part 2528 — Schedule tagged list calls and retain both binary pair projections

Base 5c89ce44a9a70b91fb9793fc9a4469aee68f9f31. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 bd705d92f448102d52ba25848f6ee438614c6c894d8cb4e3316883f2fc5623d6. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 3 | 0 | 0 | 129.957 |
| [Candidates](package/byte-check.json) | 0 | 3 | 0 | 0 | 132.833 |
| [Focused controls](controls/byte-check.json) | 165 | 0 | 0 | 0 | 162.164 |

165 of 168 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a select_val, tuple extraction, local call and cons in one function. One candidate worker and two control workers. Source and output directories were separate. Parent comparison and reference disassembly were reused. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 883 to 924 of 1656. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 36 tagged selections and the five remaining binary prefix loops now agree across the three modules. The negative open/1 fixture still differs in instructions.

Keep unpacked fields in X registers until a distinct atom equality selects a unary call. Emit the table in term order, with reverse-order arms and separate if_clause and badmatch failures. Preserve the independent bitstring guarantee for either field of a returned pair only across all incoming paths.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) include the original fixture and the [expanded cursor failure](initial/paired-input/repro.json). 93/93 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated two slots before selection. The prior cursor proof discarded the first component of a returned pair. The first isolated build reported CS0111 because a helper for append expressions already used that name. Renaming the distinct atom selection planner resolved it.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture checks source and reverse operand order, non-atomic guards, effects, and both failures. The expanded cursor test includes a mixed return alternative. Public calls check enc_Command tags, invalid commands and enc_ServiceChangeResult, plus the earlier binary length and fragmentation checks. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
