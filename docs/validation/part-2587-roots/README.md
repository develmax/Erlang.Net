# Part 2587 — Keep temporary construction values in X registers

The [source and binary identities](inputs.json) pin the previous compiler at fee53442aa5a2e51ca3f94ca35bbc0c21a9e06c7 and identify the changed compiler and test sources. Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5 supplies the development oracle. No image data is imported by the emitter.

## Release comparison

| Fresh selection | Equal | Different | Unsupported | SourceRejected | New / lost | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [Six targets and six controls](pilot-2/report.json) | 6 | 6 | 0 | 0 | 0 / 0 | 16.31 |
| [Four more targets, ten transfer cases, 35 controls and four large modules](extended-2/report.json) | 35 | 18 | 0 | 0 | 0 / 0 | 277.40 |

[Summary](verified-comparison.json), [exact paths](combined.txt), [image digests and sections](verified-images.json) and [previous immutable results](../part-2586-heap/images.json). The selected 65 files retained 41 matches and 24 differences. 5 files changed. Compiler outputs were fresh and kept apart from sources. The parent digests and reference disassembly were reused. Exit 1 records remaining differences.

The [per-function comparison](verified-instructions.json) reports 958/2549 matching normalized OTP functions in differing files, previously 958. Function gains 0, losses 0. For each changed body the arrays give OTP, parent and candidate counts in that order. Across 11 changed bodies, generated code contains 64 fewer Y references, counting occurrences in normalized operand lists including initializations. The count measures operands in static listings.

## Focused evidence

The [new test](before-roots.log) reproduced the old result. The positive case keeps X0 as a GC root while a saved result is captured. The negative cases retain the old X0 after construction or overwrite it before the capture. The [Erlang probe](root_projection.erl) and [driver](root.eval) check nested capture and failure on a separate input. Compare [OTP](root_projection.log), [parent](before.log), [first candidate](after.log) and [final candidate](final.log). An [additional regression](before-failure.log) exposed a restore on a guard failure edge that kept a single register live too long. The final candidate tracks only live edges and removes the redundant restore. The frame used four slots in the parent, three in the first candidate, and two in the final candidate and OTP. Both captures use X0. The returned values for 128 nested captures and one failure agree. Move order and label layout still differ.

[Follow-up sites](review-verified.json) list X0 saves immediately after a call with a tuple read in the next 14 diagnostic instructions before a transfer or frame boundary. Each row records the module, function, save and read offsets. The list is for triage only and is independent of the compiler.

[The selected tests](verified-tests.txt) passed in groups of [13](pilot-tests2.json), [180](verified-1.json), [168](verified-2.json) and [3](verified-0.json). [ERTS load and module identity](native-final/results.json) cover all 24 different images. The [compiler driver](driver-final/results.json) compares erl_lint and beam_core_to_ssa on the [same source](../part-2585-frame-values/driver6/pattern_matrix.erl). Reused execution evidence requires identical whole-file SHA-256.

Set DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=0 before dotnet. Used SDK 10.0.400, dotnet build -m:1 --no-restore --no-dependencies, isolated prepared outputs, Erlang.Tests.dll with --report and exact --case values, then [Erlang.BeamCorpus with two workers](compare-control-2.ps1). Layout, [source admission](source-admission.json), [resource plan](source-resource.json) and [MFA bindings](mfa.json) passed. [Checksum changes](source-bindings.json) contain no workflow logic edits. [Readiness](summary-readiness.json) uses the historical Part 2129 full regression. The complete project gate, native matrix and uncached 1,366-file acceptance remain pending.
