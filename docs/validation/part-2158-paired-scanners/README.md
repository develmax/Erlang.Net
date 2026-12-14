# Part 2158 — Paired scanners and catch scopes

Base a5ec961596b3d6f5da20aff38c5c168c59a5b696. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 908C2D204CF6223FB547955A43785C832CF64B73C8169405ADED285DCB10CD5B, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [41-path sample](package/byte-check.json) | 2 | 39 | 0 | 0 | 21.100 |
| [Earlier matches](controls/byte-check.json) | 190 | 0 | 0 | 0 | 28.094 |

New whole-file matches are asn1ct_tok, snmpc_tok. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, and the gains from Parts 2149 to 2157. prim_eval uses the assembly input. Total 192 equal and 39 different on 231 distinct paths. These measurements exclude 1,135 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 450 to 474 of 1268 on the 41 paths remaining after [Part 2157](../part-2157-guarded-map-folds/delta.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 6 pairs. The release probes exercise tokenization through callbacks and a linked server, reserved words, numbers, quoted input, nested comments, invalid digits and missing files. Fixtures exercise malformed pair producers, guard failures, open filters with improper tails and exception propagation. The synthetic disassemblies still have differences, recorded under [diagnostics](initial/package/). These probes establish only the behavior and instruction properties exercised.

## Local validation and failures

The [parent](initial/parent-focused.log) fails on a name bound in a sibling case arm. The [focused regression](initial/probe-focused.log) then passed using the iteration d compiler. A [probe launch](initial/probes/ref-asn1ct_tok.log) expanded the single input path into character arguments. Passing one directory argument fixed the [reference run](initial/probes/ref-io.log). An intermediate scan reloaded the head from Y despite the live X value. Keeping the source register across independent saves fixed the extra reload.

[Explicit checks](selected-tests.txt) passed 1605/1605. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
