# Part 2159 — Checked state transitions and guarded replies

Base cc1344c8669cf8c691bdf56591a0f8db8f11e140. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 7A34ECA85D652844F6FBCE600A01814976B9A57A92E08723240CF3C5C9CAAAE0, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [39-path sample](package/byte-check.json) | 3 | 36 | 0 | 0 | 17.320 |
| [Earlier matches](controls/byte-check.json) | 192 | 0 | 0 | 0 | 28.628 |
| [Historical paths outside the earlier sample](historical/byte-check.json) | 535 | 3 | 0 | 0 | 177.762 |

New whole-file matches are eunit_tty, erl_compile_server, tftp_file. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, and the gains from Parts 2149 to 2158. prim_eval uses the assembly input. Total 195 equal and 36 different on 231 distinct paths. The independent historical selection brings this build to 730 equal on 769 paths. The remaining 597 paths are outside this measurement. The three [older differences](historical/revisit.txt) also failed whole-file comparison with the compiler used in [Part 2129](historical/initial-extra/report.json) and with the [immediate parent](historical/parent-extra/report.json). application_starter and misc_supp differ in saved argument assignments. xmerl_sax_simple_dom differs in the order of the list projection and register reuse. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 424 to 470 of 1218 on the 39 paths remaining after [Part 2158](../part-2158-paired-scanners/delta.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. The worklist also includes the three older differences. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 6 pairs. The release probes exercise listener events and error records, monitored jobs, invalid keys and configuration, TFTP option rejection, in-memory reads, EOF and short writes. Fixtures exercise checked and open transitions, improper generators, non-numeric division and evaluation order. Two synthetic disassemblies still have differences, recorded under [diagnostics](initial/package/). These probes establish only the behavior and instruction properties exercised.

## Local validation and failures

The [parent](initial/parent-focused.log) failed the new map transition assertion. The [focused regression](initial/f-focused.log) passed on iteration f. A duplicate nested type name broke [build b](initial/b-build.log). Qualifying the name by its role resolved the conflict. The read scheduler moved a payload across a heap check in [iteration e](initial/e/delta.json). Recording the field as a live root of the successor frame preserved the projection. Temporary tracing was removed before iteration f.

[Explicit checks](selected-tests.txt) passed 1606/1606. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
