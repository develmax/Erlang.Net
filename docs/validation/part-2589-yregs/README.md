# Part 2589 — Keep call results in X0 across proven live edges

The [source and binary identities](inputs.json) pin the previous compiler at 4e8aaf93e5454242fc3039dd4b5d3580af98d466 and identify the changed compiler and test sources. Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5 supplies the development oracle. No image data is imported by the emitter.

## Release comparison

| Fresh selection | Equal | Different | Unsupported | SourceRejected | New / lost | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [Six targets and six controls](pilot-1/report.json) | 6 | 6 | 0 | 0 | 0 / 0 | 16.88 |
| [Four more targets, ten transfer cases, 35 controls and four large modules](extended-1/report.json) | 35 | 18 | 0 | 0 | 0 / 0 | 207.79 |

[Summary](comparison.json), [exact paths](combined.txt), [image digests and sections](images.json) and [previous immutable results](../part-2588-projections/images.json). The selected 65 files retained 41 matches and 24 differences. 9 files changed. Compiler outputs were fresh and kept apart from sources. The parent digests and reference disassembly were reused. Exit 1 records remaining differences. The scope hashes in the receipts cover the Windows CRLF lists, while tracked copies use LF. All 65 paths, all 364 case names, the baseline compiler and the corpus driver were checked against Part 2588. An initial raw comparison of list digests against tracked LF copies failed on pilot.txt. Checking the exact local hashes and accounting for the line endings resolved it without changing selection.

The [per-function comparison](instructions.json) reports 958/2549 matching normalized OTP functions in differing files, previously 958. Function gains 0, losses 0. For each changed body the arrays give OTP, parent and candidate counts in that order. Across 39 changed bodies there are 142 fewer occurrences of Y operands in the normalized listings, including initializations. Frame widths improved to the OTP width in 6 functions and moved away in 0.

[Priority and remaining work](triage.md) distinguishes overlapping observations from blockers. The [per-function records](first-events.json) preserve the same module, function, index, group, expected and actual operation and frame-size fields as Part 2588.

## Focused evidence

The first candidate [failed](initial/final-0.log) the existing branch join frame check. Its [measurements](initial/comparison.json), [images](initial/images.json) and [source hashes](initial/source-bindings.json) belong to that rejected build. It released an incoming value while copying into a shared home. The final version reserves that home through the join. The [targeted rerun](join-fixed.json) covers both this failure and the new guard regression. The [join fixture](beam_branch_join.erl) uses [four inputs](branch.eval). The [reference](beam_branch_join-execution.log) and [parent](join-old-execution.log) use four slots, the [rejected build](join-new-execution.log) three and the [corrected compiler](join-fixed-execution.log) four. The corrected join fixture is byte-identical to the parent C# fixture. The reference also trims the frame after the join. This is still missing in the direct output.

The [new regression](before-live.log) failed on the previous compiler. It retains a continuation of width zero in the absence of clobbers, and requires the save when either exit clobbers X0 before its last use. [Short-circuit fixture](guard_logic.erl) and [runner](logical.eval) compare 137 inputs, including both true exits, the false exit and a separate conditional clobber. See [OTP](guard_logic.log), [parent](logical-before.log) and [candidate](logical-after.log). A [second control](guard_result.erl) uses [134 inputs](probe.eval) on [OTP](guard_result.log), [parent](before.log) and [candidate](candidate.log). Each input checks two exported functions. These observations do not establish full library semantics.

[The selected tests](selected-tests.txt) passed in groups of [13](pilot-tests.json), [180](final-1.json), [168](final-2.json) and [3](final-0.json). [ERTS load and module identity](native6/results.json) cover all 24 different images. The [compiler driver](driver6/results.json) compares erl_lint and beam_core_to_ssa on the [same source](../part-2585-frame-values/driver6/pattern_matrix.erl). Reused execution evidence requires identical whole-file SHA-256.

Set DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=0 before dotnet. Used SDK 10.0.400, dotnet build -m:1 --no-restore --no-dependencies, isolated prepared outputs, Erlang.Tests.dll with --report and exact --case values, then [Erlang.BeamCorpus with two workers](compare-control-2.ps1). Layout, [source admission](source-admission.json), [resource plan](source-resource.json) and [MFA bindings](mfa.json) passed. [Checksum changes](source-bindings.json) contain no workflow logic edits. [Readiness](summary-readiness.json) uses the historical Part 2129 full regression. The complete project gate, native matrix and uncached 1,366-file acceptance remain pending.
