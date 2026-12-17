# Part 2588 — Allocate temporary X registers for projections

The [source and binary identities](inputs.json) pin the previous compiler at 650c4bb3b878c939990a0182ec71ce2674b24673 and identify the changed compiler and test sources. Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5 supplies the development oracle. No image data is imported by the emitter.

## Release comparison

| Fresh selection | Equal | Different | Unsupported | SourceRejected | New / lost | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [Six targets and six controls](pilot-1/report.json) | 6 | 6 | 0 | 0 | 0 / 0 | 11.98 |
| [Four more targets, ten transfer cases, 35 controls and four large modules](extended-1/report.json) | 35 | 18 | 0 | 0 | 0 / 0 | 216.29 |

[Summary](comparison.json), [exact paths](combined.txt), [image digests and sections](images.json) and [previous immutable results](../part-2587-roots/verified-images.json). The selected 65 files retained 41 matches and 24 differences. 14 files changed. Compiler outputs were fresh and kept apart from sources. The parent digests and reference disassembly were reused. Exit 1 records remaining differences.

The [per-function comparison](instructions.json) reports 958/2549 matching normalized OTP functions in differing files, previously 958. Function gains 0, losses 0. For each changed body the arrays give OTP, parent and candidate counts in that order. Across 72 changed bodies there are 734 fewer occurrences of Y operands in the normalized listings, including initializations. Frame widths improved to the OTP width in 14 functions and moved away in 0.

[Triage of the three leading diagnostic groups](triage.md) separates the fixed sample from older census observations.

## Focused evidence

The [new regression](before-fields.log) first failed using the previous compiler. The [live input](live_result.erl) needs the head of a singleton list across calls. Compare the [pinned OTP](live_result.log), [parent](old.log) and [candidate](live-final.log). The [driver](live.eval) runs 128 normal inputs and checks six malformed terms including a nonempty improper list for the exact badmatch value. A separate [terminal use](projected_result.erl) and [existing trim](guarded_result.erl) use the same execution checks. See [terminal execution](probe-final.log) and [trim execution](guard-final.log). These exercise observable results independently from frame sizes and instruction counts.

[The selected tests](selected-tests.txt) passed in groups of [13](pilot-tests.json), [180](final-1.json), [168](final-2.json) and [3](final-0.json). [ERTS load and module identity](native6/results.json) cover all 24 different images. The [compiler driver](driver6/results.json) compares erl_lint and beam_core_to_ssa on the [same source](../part-2585-frame-values/driver6/pattern_matrix.erl). Reused execution evidence requires identical whole-file SHA-256.

Set DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=0 before dotnet. Used SDK 10.0.400, dotnet build -m:1 --no-restore --no-dependencies, isolated prepared outputs, Erlang.Tests.dll with --report and exact --case values, then [Erlang.BeamCorpus with two workers](compare-control-2.ps1). Layout, [source admission](source-admission.json), [resource plan](source-resource.json) and [MFA bindings](mfa.json) passed. [Checksum changes](source-bindings.json) contain no workflow logic edits. [Readiness](summary-readiness.json) uses the historical Part 2129 full regression. The complete project gate, native matrix and uncached 1,366-file acceptance remain pending.
