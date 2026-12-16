# Part 2166 — Binary cursor folds and measured sequence fields

Base b3c968a49f32b2b67ede5d807296d3038d3834da. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 714BFD14C35FB2B576BD46BB05B5D1420600B60412604148099D4A5C00707368, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [33-path sample](package/byte-check.json) | 3 | 30 | 0 | 0 | 44.115 |
| [Earlier matches](controls/byte-check.json) | 760 | 0 | 0 | 0 | 198.475 |

New whole-file matches are OTP-PKIX-Relaxed, OTP-PKIX, PKIX1Explicit-2009. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2165, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 763 equal and 30 different on 793 distinct paths. These measurements exclude 573 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [complete diagnostic snapshot](../part-2161-guarded-scans/census/README.md) now covers the 1,366 paths on the earlier Part 2159 compiler. It is recorded separately from this measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 1772 to 1808 of 2477 on a mixed baseline of 30 residuals from [Part 2165](../part-2165-guard-prefixes/README.md) and three paths from the Part 2159 diagnostic group 4, with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 6 pairs. Each release probe exercised 13 inputs through the public partial decoder, including a successful outer sequence with an opaque inner value, indefinite lengths, truncation, missing fields and wrong tags. Three fixtures cover variable-width prefixes, a counted loop with a separate open entry, short inputs, field order, repeated variables, conversion errors and optional lengths. Both sides returned the same observations in all six runs. Normalized fixture matches total 21/26 (prefix_cursor 6/7, beam_checked_members 12/13, optional_lengths 3/6). [Diagnostics](initial/package/) retain the differences in open entries and pair construction. No library-wide behavioral claim follows from these checks.

## Local validation and failures

The [parent compiler](initial/parent-focused.log) failed the cursor assertion. [Build a](initial/a-build.log) needed a qualified pattern type. [Build b](initial/b/report.json) matched 35 additional normalized functions but no complete files. Two modules had identical normalized listings while the raw Code and Type sections exposed an incorrect bit unit. [Build c](initial/c/report.json) distinguished binary tails from match contexts, matching two files. Optional lengths still lacked numeric proofs in PKIX1Explicit-2009. [Build d](initial/d-build.log) exposed a local name collision. [Build e](initial/e/report.json) verified the third file alone. The [explicit selection](selected-tests.txt) passed 1624/1624 on the final build including the new regression assertions. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
