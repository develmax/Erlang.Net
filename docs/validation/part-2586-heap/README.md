# Part 2586 — Combine heap requirements for closure and data construction

The [source and binary identities](inputs.json) pin the previous compiler at 34afb38e548e22505bfe79470035ef9bfc9e4903 and identify the changed compiler and test sources. Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5 supplies the development oracle. No image data is imported by the emitter.

## Release comparison

| Fresh selection | Equal | Different | Unsupported | SourceRejected | New / lost | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [Six targets and six controls](pilot-1/report.json) | 6 | 6 | 0 | 0 | 0 / 0 | 12.71 |
| [Four more targets, ten transfer cases, 35 controls and four large modules](extended-1/report.json) | 35 | 18 | 0 | 0 | 0 / 0 | 223.99 |

[Summary](comparison.json), [exact paths](combined.txt), [image digests and sections](images.json) and [previous immutable results](../part-2585-frame-values/tested-images.json). The selected 65 files retained 41 matches and 24 differences. 10 files changed. Compiler outputs were fresh and kept apart from sources. The parent digests and reference disassembly were reused. Exit 1 records remaining differences.

The [per-function comparison](instructions.json) reports 958/2549 matching normalized OTP functions in differing files, previously 958. Function gains 0, losses 0. For each changed body the arrays give OTP, parent and candidate counts in that order. Across 61 changed bodies there are 85 fewer test_heap or allocate_heap instructions. 61 moved closer to the OTP reservation count, 0 moved farther away. Equal counts alone do not guarantee identical operands or placement.

## Focused evidence

The [fixture](heap_probe.erl) failed the [new regression](before-heap.log) before the change. Compare [OTP](heap_probe.log), [parent](before.log) and [candidate](after.log). The shared block scan accumulates words, float objects and fun objects independently, retaining the first root prefix. The two straight-line functions now reserve 3 words and one function, and 7 words and two functions, respectively. Reservations remain separate at phash2 and on the case arms. The [execution driver](heap.eval) invoked all closures, including both arms, and verified their captured values in all three variants. Allocation opcodes and frame placement still differ from OTP.

[The selected tests](selected-tests.txt) passed in groups of [13](pilot-tests.json), [180](final-1.json), [168](final-2.json) and [3](final-0.json). [ERTS load and module identity](native6/results.json) cover all 24 different images. The [compiler driver](driver6/results.json) compares erl_lint and beam_core_to_ssa on the [same source](../part-2585-frame-values/driver6/pattern_matrix.erl). Reused execution evidence requires identical whole-file SHA-256.

Set DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=0 before dotnet. Used SDK 10.0.400, dotnet build -m:1 --no-restore --no-dependencies, isolated prepared outputs, Erlang.Tests.dll with --report and exact --case values, then [Erlang.BeamCorpus with two workers](compare-control-2.ps1). Layout, [source admission](source-admission.json), [resource plan](source-resource.json) and [MFA bindings](mfa.json) passed. [Checksum changes](source-bindings.json) contain no workflow logic edits. [Readiness](summary-readiness.json) uses the historical Part 2129 full regression. The complete project gate, native matrix and uncached 1,366-file acceptance remain pending.
