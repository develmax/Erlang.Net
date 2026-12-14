# Part 2153 — Record dispatch, captured generators and message loops

Base 9d7c5be07358ffe237d4ed8f8d93977c8d7c948b. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 626AA52E92FB170E1D49ECF868E4664E851595F1C3B7F6542986479C98CFD1E3, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [61-path sample](package/byte-check.json) | 6 | 55 | 0 | 0 | 20.882 |
| [Earlier matches](controls/byte-check.json) | 170 | 0 | 0 | 0 | 23.543 |

New whole-file matches are ct_telnet_client, dialyzer_coordinator, diameter_gen_doic_rfc7683, mod_range, wrap_log_reader, xmerl. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, and the gains from Parts 2149 to 2152. prim_eval uses the assembly input. Total 176 equal and 55 different on 231 distinct paths. These measurements exclude 1,135 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 716 to 785 of 1812 on the 61 paths remaining after [Part 2152](../part-2152-ordered-projections/delta.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 9 pairs. The checks exercise HTTP request records and XML input, two simulated Telnet peers, Dialyzer collector messages, missing disk logs and generated Diameter getters, setters and failures. Synthetic modules test shared and guarded atom exits, short and malformed binary values, input aliases, selective receive, list recursion and transformed records. The synthetic atom_schedule guard and repeated-variable fallback still produce different instructions, with shifted labels on module_info. All 24 record_select and 8 mail_projection functions agree after normalizing line filenames. These probes establish only the behavior and instruction properties exercised.

## Local validation and failures

The [parent test](initial/parent-focused.log) failed to combine equivalent atom exits. [Initial evidence](initial/) includes the independent binary selector check, the repeated-variable rejection and the original regression failures. A test originally counted a line outside the function body and another applied a two-argument selector to a three-argument function. A stale Parser.cs checksum stopped MFA binding and readiness. Refreshing only that hash restored both checks. The tests now check the exact instruction after the final move and identify overloads only for the generated accessors.

[Explicit checks](selected-tests.txt) passed 1538/1538. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
