# Part 2165 — Shared guard prefixes and live callback arguments

Base 2f4efced02fcdea5dafc3495479368421d5ea1ce. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 8BD38923C0DDB32554E0E78895E36EC12823E8389E5E20BCF85C9692AB876FC0, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [37-path sample](package/byte-check.json) | 7 | 30 | 0 | 0 | 17.326 |
| [Earlier matches](controls/byte-check.json) | 753 | 0 | 0 | 0 | 150.131 |

New whole-file matches are cdv_multi_wx, observer_sys_wx, dyntrace, ssl_pem_cache, ssl_server_session_cache, ex_canvas, ex_canvas_paint. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2164, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 760 equal and 30 different on 790 distinct paths. These measurements exclude 576 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [complete diagnostic snapshot](../part-2161-guarded-scans/census/README.md) now covers the 1,366 paths on the earlier Part 2159 compiler. It is recorded separately from this measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 444 to 513 of 1182 on a mixed baseline of 30 residuals from [Part 2164](../part-2164-terminal-projections/README.md) and seven paths from the Part 2159 diagnostic group 0, with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 13 pairs. The release probes cover callback mode, malformed events, cache lookups, invalidation, DOWN handling and dyntrace argument guards. No GUI session was started. Six independent fixtures check guard order, exception paths, record updates, closure destinations and Y-slot reuse. All thirteen output pairs agree. Normalized fixture matches total 38/62 (prefix_tails 6/8, checked_retry 7/8, resource_fields 9/9, ordered_buffer 0/8, argument_slots 13/26, receiver_slots 3/3). [Instruction differences](initial/package/) include helper bodies, labels and make_fun3 identity fields. No library-wide behavioral claim follows from these checks.

## Local validation and failures

[Iterations a to e](initial/) matched 0/7, 2/7, 2/3, 1/2 and 2/2 files. The [parent assertion](initial/parent-focused.log) failed on guard prefixes. The first combined build passed 1,621 of 1,623 cases and lost four [controls](initial/controls/report.json). A constrained callback result caused an unnecessary early move in scheduler and systools_lib. The projected constructor allocated a new slot despite a dying second argument in ex_notebook and ex_radioBox. The reflection adapter for deferred tuple reads lacked the new call classification argument. The [callback correction](initial/f/report.json) restored two matches. The [constructor correction](initial/g/report.json) deferred overlapping intervals to the existing allocator, restoring both remaining matches. The [explicit selection](selected-tests.txt) passed 342/342 on the final build including both original failures. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
