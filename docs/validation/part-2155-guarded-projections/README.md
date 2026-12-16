# Part 2155 — Guarded projections and protected key lookups

Base 4d0b71b1806b14918392160cc87fc45c157132e0. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 74170F83BE9AAC185F72F3584633F63D01C7B58E6B37B6A9EB0BC9FFE548BA76, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [51-path sample](package/byte-check.json) | 4 | 47 | 0 | 0 | 19.222 |
| [Earlier matches](controls/byte-check.json) | 180 | 0 | 0 | 0 | 26.389 |

New whole-file matches are disk_log_server, snmpa_app, erl_anno, tags. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, and the gains from Parts 2149 to 2154. prim_eval uses the assembly input. Total 184 equal and 47 different on 231 distinct paths. These measurements exclude 1,135 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 594 to 660 of 1570 on the 51 paths remaining after [Part 2154](../part-2154-closure-generators/delta.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 7 pairs. The release probes cover absent disk logs, error and close messages, annotation boundaries, invalid fields, tag generation with missing files and SNMP configuration. Separate Erlang fixtures exercise integer bounds, improper lists, nested tags, predicate order, missing tables and exception identity with previously bound values. The synthetic disassemblies still have differences, recorded under [diagnostics](initial/package/). These probes establish only the behavior and instruction properties exercised.

## Local validation and failures

An early [native failure](initial/c/protected_keys-c.log) returned case_clause instead of try_clause when a tuple field was already bound outside the protected expression. Excluding existing bindings from fresh projections restores [the expected failure](initial/d/protected_keys-c.log). The first assertion also rejected a valid dead-slot clear after the comparison. It now checks the clear occurs after the test. The corrected assertion [fails on the parent](initial/old-focused.log) and [passes on the change](initial/retry-focused.log).

[Explicit checks](selected-tests.txt) passed 1559/1559. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
