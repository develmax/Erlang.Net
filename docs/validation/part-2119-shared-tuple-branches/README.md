# Part 2119 — Place request frames after dispatch and share nested tuple checks

Parent `53c6498716f9f5aa5ff359e7a4cbb17efd6a60a8`. Direct compiler SHA-256 `E4299A0EF4A639D5D6D2CD3551B4867ABA2AF9B3CA293CD76F33124F40FE566A`. SDK 10.0.400 and Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`.

| BeamCorpus with fresh results and one worker | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | --- | --- | --- | --- | --- |
| [Twelve modules](sample/modules.txt) | 3 | 9 | 0 | 0 | 4.2905583 |
| [Three controls](controls/modules.txt) | 3 | 0 | 0 | 0 | 0.9372089 |

[Whole files](sample/byte-check.json) and [controls](controls/byte-check.json) confirm one gain, asn1ct_func, and zero losses. The new 9,060-byte image has SHA-256 `c5b8a0213cf6149f9b8b9d564e595430c28d339a6978c7fbace3a9c23db3cea2`. [No other file changed](final-physical-delta.json). Independent [single-module compilation](request/report.json) produced the same image.

The direct C# planner shares nested product tests when both list clauses require the same shape. Conditional field updates release inputs after each last use. The worklist loop retains the incomplete pair until the match succeeds and orders badmatch before the outer failure block. Mixed request clauses with distinct tuple arities and atom selectors allocate frames per branch. Only a recursive worker with a pair constructor on every normal exit can omit the checked pair match. Unrecognized shapes retain ordinary lowering.

[Parent failure](parent-focused.log) and [first focused pass](instructions/check.log) cover the three initial branches. The initial dispatch build [failed](request/request-error.log) because a primary constructor parameter was read as a member. Moving the return proof to the module compiler corrected the error. The expanded fixture and [36 exact cases](focused.log) passed. [Instruction matches](instructions/entry-delta.json) rose from 194 to 198 of 266, including 21/21 for asn1ct_func. [Remaining list](instructions/differences.tsv) has 68 differing and two extra functions. [Reference](instructions/generators.ref), [parent](instructions/generators.parent) and [direct](instructions/generators.actual) use rebased labels. Unchanged functions outside the changed image reuse saved disassembly.

[Windows ERTS](native/asn.eval) checked invalid keys, dependency insertion and repeated lookup, generated names and two callbacks. [Reference output](native/reference.out) and [direct output](native/candidate.out) agree on all 158 bytes. [Source checks](source-admission.json), [layout](style-check.log) and [Resource529](source-resource.json) passed. [Readiness](readiness-result.json) retains the historical Part 2071 full managed report. Full regression and uncached 1,366-image comparison remain open.
