# Part 2162 — Singleton record columns and mixed binary dispatch

Base efe51700b897f8869da50547572ca6762b78ede9. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 6C07595BEB8FED01B7DED85FFC782606DBD313EE42B7A3311F68BC9D9A9E7110, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [34-path sample](package/byte-check.json) | 4 | 30 | 0 | 0 | 16.191 |
| [Earlier matches](controls/byte-check.json) | 739 | 0 | 0 | 0 | 162.895 |

New whole-file matches are diameter_gen_acct_rfc6733, diameter_gen_base_accounting, diameter_gen_base_rfc3588, diameter_gen_base_rfc6733. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2161, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 743 equal and 30 different on 773 distinct paths. These measurements exclude 593 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [complete diagnostic snapshot](../part-2161-guarded-scans/census/README.md) now covers the 1,366 paths on the earlier Part 2159 compiler. It is recorded separately from this measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 805 to 825 of 1494 on a mixed baseline of 30 residuals from [Part 2161](../part-2161-guarded-scans/README.md) and four generated dictionaries from the Part 2159 diagnostic groups 2 and 4, with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 7 pairs. The four release probes exercise single-field record access, update errors, message selection, forwarded headers, missing exact keys, invalid maps, successful encodings, short inputs and trailing bits. Three independent fixtures exercise the dispatch tables, byte packing and both a singleton module and an exported dynamic target. All seven output pairs agree and all 14 normalized fixture functions agree. See [diagnostics](initial/package/). No library-wide behavioral claim follows from these checks.

## Local validation and failures

[Iteration a](initial/a/report.json) reproduced four release files. [Separate fixture checks](initial/fixture/) exposed two other code differences. The small binary group needed a packed integer comparison. An exported target required the module to stay in X until after the map update. The earlier send fixture folded constant atom conversions. The final fixture exercises three distinct remote call sites. [Iteration b](initial/b/report.json) retained the four matches. The [parent compiler](initial/parent-focused.log) failed the record layout assertion. The [updated compiler](initial/b-focused.log) passed. The [explicit selection](selected-tests.txt) passed 1621/1621. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
