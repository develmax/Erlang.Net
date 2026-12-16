# Part 2171 — Prefix dispatch, range checks and record folds

Base edcc5f0ea1bac81faea252824c36c1764bb6efc5. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 D07DD3C4534562338D0DAF997917DECFF7E7547A6FFECBA61BC01499B62A25B7, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Three-parser sample](package/byte-check.json) | 3 | 0 | 0 | 0 | 173.677 |
| [Earlier matches](controls/byte-check.json) | 778 | 0 | 0 | 0 | 241.278 |

New whole-file matches are megaco_text_parser_v1, megaco_text_parser_v2, megaco_text_parser_v3. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2170, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 781 equal and 0 different on 781 distinct paths. These measurements exclude 585 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [complete diagnostic snapshot](../part-2161-guarded-scans/census/README.md) now covers the 1,366 paths on the earlier Part 2159 compiler. It is recorded separately from this measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 3035 to 3241 of 3241 on three generated parsers from [Part 2170](../part-2170-inline-reductions/README.md), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) also check extra definitions.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 6 pairs. Scanner input covered service changes, abbreviated and full methods, termination audits, context IDs at bounds, transaction acknowledgements, stream parameters, command prefixes and malformed tokens. Two full requests per version must parse successfully. Three independent programs exercise returned intervals, calls without range proofs, shared suffixes, incomplete and improper prefixes, retained records, and non-default initial values. Behavior comparisons use output bytes and exit status. Strict fixture instruction comparisons including raw labels matched 2/6 prefix_tests, 1/7 checked_limits and 1/5 retained_state functions. These fixtures remain outside the release cohort. Each image passed its behavioral assertions.

## Local validation

[Build f](initial/f-build.log) used an inaccessible constructor parameter. [Build g](initial/g-build.log) selected an incompatible nullable span comparison. The updated emitter uses an explicit enumerable comparison and proves list and record preservation over the same recursive edges. The [first paired run](initial/b/delta.json) lost a reduction because expanded bindings took precedence over an existing plan. Check the original arguments first. [Run c](initial/c/stderr.log) localized the two accumulator proof failures. After inlining, inspect the sequence that contains the invocation and account for all other uses. [Run j](initial/j/receipt.json) picked up the same compiler as [run i](initial/i/receipt.json). An overlapping incremental build skipped the changed source. Exclude this result. [Run k](initial/k/receipt.json) checked the new signature by reflection before compilation of the two affected files. The final result comes from one fresh compiler build after formatting.

The [parent](initial/parent-focused.log) failed the new suffix assertion. The [selection](selected-tests.txt) passed 845/845. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
