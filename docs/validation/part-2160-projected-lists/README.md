# Part 2160 — List entry frames, projected generators and protected formatting

Base b52dd791ebf78e144d80f4f09971665846418722. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 E80C6D3938C5CA47DCE2DBF50A0688734D9D6EE63592B2D91FBD49FE1D6D8852, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [39-path sample](package/byte-check.json) | 6 | 33 | 0 | 0 | 21.869 |
| [Earlier matches](controls/byte-check.json) | 730 | 0 | 0 | 0 | 224.917 |

New whole-file matches are erl2html2, application_starter, data_publisher, etop_txt, misc_supp, xmerl_sax_simple_dom. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2159, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 736 equal and 33 different on 769 distinct paths. These measurements exclude 597 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [separate diagnostic snapshot](census/README.md) covers 480 more paths on the Part 2159 compiler, including 479 different files and one rejected source. It does not extend the Part 2160 measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 419 to 458 of 1170 on the 39 paths remaining after [Part 2159](../part-2159-checked-servers/README.md), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 8 pairs. The release probes exercise filtered tuples and startup phases, invalid arguments, a nested XML element stack, subscriber removal, terminal formatting and error paths. Both HTML conversions produced the same bytes for [probe.erl](native/probe.erl). Fixtures exercise tuple slot order, open calls, record projections and rejected counters. The synthetic disassemblies still have differences, recorded under [diagnostics](initial/package/). These probes establish only the behavior and instruction properties exercised.

## Local validation and failures

The initial list_pair fixture used a single clause. The later multi-clause fixture exercises the shared record projection. The [parent](initial/parent-focused.log) failed the new recursive frame assertion. The [focused regression](initial/g-focused.log) passed on iteration g. The [first layout build](initial/d-build.log) exposed a local name collision. The [early ordering pass](initial/f/delta.json) ran before physical block placement and missed a pair of independent assignments. Checking after placement retained the input to case_end and ordered the two branches correctly.

The [explicit selection](selected-tests.txt) passed 1616/1617 on the first run. A [protected try test](focused-465.log) reached the harness timeout in 15.604 seconds while a compiler build, corpus work and opcode diagnostics overlapped. The [isolated run](isolated.json) passed 1/1 on the same compiler in 13.592 seconds with the unchanged 15-second budget. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
