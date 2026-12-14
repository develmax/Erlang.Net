# Part 2157 — Guarded map folds and protected closures

Base e1b217895687df8c856122fe83fa483ef0ecd332. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 E0B9ED835C14EB244B50C9FF04603FF8D9841853EEEA75F76974EF1D41C359BB, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [44-path sample](package/byte-check.json) | 3 | 41 | 0 | 0 | 16.739 |
| [Earlier matches](controls/byte-check.json) | 187 | 0 | 0 | 0 | 28.331 |

New whole-file matches are inets, raw_file_io_inflate, snmpa_acm. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, and the gains from Parts 2149 to 2156. prim_eval uses the assembly input. Total 190 equal and 41 different on 231 distinct paths. These measurements exclude 1,135 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 483 to 527 of 1345 on the 44 paths remaining after [Part 2156](../part-2156-map-continuations/delta.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 7 pairs. The release probes exercise two cache paths and malformed inputs in SNMP access checks, inets service exits and version output, zlib decompression and reset, and scanner tokens including end of input. Fixtures exercise floating and overlapping intervals, repeated pattern variables, protected closure creation and exceptional calls. JSON envelopes preserve trailing spaces in diagnostic logs. The synthetic disassemblies still have differences, recorded under [diagnostics](initial/package/). These probes establish only the behavior and instruction properties exercised.

## Local validation and failures

The [parent](initial/parent-focused.log) fails the interval regression. The scanner [reference probe](initial/probes/ref-snmpc_tok.log) originally omitted the terminal token. The [corrected probe](initial/probes/ref-corrected.log) includes it. On [iteration d](initial/d/report.json) the inflate module had all 23 normalized functions equal. The missing lower bound in the type table also changed the typed register operand in Code. Propagating the failed less-than edge restored both. Independent lexical scopes and sequential effect slots fixed the access cache. [The focused regression](initial/e-focused.log) passed.

[Explicit checks](selected-tests.txt) passed 1584/1584. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
