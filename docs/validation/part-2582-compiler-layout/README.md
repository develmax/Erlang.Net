# Part 2582 — Compiler layout and direct emission audit

The [source map](paths.tsv) is relative to src/Compiler/Erlang.Compiler/Compilation. Baseline 526c5e4f37a2795cc5d94321d9077cf6414e1c28, Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5. [Build identities](verified.json). The local baseline has the same compiler sources as the merged Part 2581 compiler. Git reported exactly 2,229 R100 renames. All 2,252 tracked C# blobs and all raw file hashes were preserved, including 21 existing nested files. Only the two entry classes remain directly under Compilation.

## What the code does

CodeGeneration.CompileBeamModule preprocesses and parses an Erlang source module. The direct path performs reachability and lowering, selects instructions in BeamModuleCompiler and assembles the computed chunks in BeamContainerWriter. The default comparison in Erlang.BeamCorpus calls CompileBeamFile, then reads the original file and compares all bytes. Release profiles, assembler input and optional pass providers are distinct paths. The audit inspected the direct entry, emitter, release profiles, output writer and comparison boundary. It did not establish that every specialization is general.

The C# directory contains 2,175 partial declarations of BeamModuleCompiler across files. Many include a nested GeneralEmitter. OTP lib/compiler/src at the pin has 70 tracked files, including 57 Erlang modules and seven headers. The project boundaries differ. Examples of narrow structural matching include ReadCertificateNameCheck and TryEmitWxObjectCommand. Folder placement does not change these algorithms or prove parity.

## Build and comparison

Built with SDK 10.0.400 using dotnet build src/Compiler/Erlang.Compiler --no-restore -m:1 -p:BuildProjectReferences=false -p:UseSharedCompilation=false and a fresh output directory with matching dependencies. The [build](compiler-build.log) and repository [style check](style-check.log) passed. Executed the existing unchanged test assembly with the new compiler and the explicit [case list](selected-tests.txt) in two disjoint groups. [198 checks](focused-0.json) and [two module checks](focused-single.json) passed.

| Whole-file measurement | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: |
| Before versus installed OTP | 41 | 17 | 0 | 0 |
| After versus installed OTP | 41 | 17 | 0 | 0 |
| After versus before | 58 | 0 | 0 | 0 |

Erlang.BeamCorpus used the pinned release inputs, --jobs 2 and --modules-file with the [58 paths](scope.txt). The original build used the [seven](../part-2581-captured-types/package/receipt.json) and [41](../part-2581-captured-types/controls/receipt.json) existing Part 2581 images plus fresh [six](before-10/receipt.json) and [four](before-extra/receipt.json) comparisons. Recompiled all 58 after the move in 196.614 seconds. The [report](after/report.json) and [receipt](after/receipt.json) preserve the nonzero comparison exit for 17 differences. [All three hashes per image](images.json) accompany direct byte comparisons. No gains or losses. [Windows ERTS](native/results.json) loaded all 17 different images and checked their module identities and exports, without asserting full module behavior.

## Independent source fixtures

The new source fixtures [alder](source/alder_6713.erl), [rowan](source/rowan_9041.erl) and [hazel](source/hazel_4186.erl) were compiled from strings through the public C# CompileBeamModule method using only source and basename. No corresponding reference files existed when the first C# outputs were produced. The first two differ by module name. The third changes the threshold and addend. The same invalid expression in bad_layout_probe was [rejected](after-probe/rejected.txt) before and after the move.

Build the three sources with pinned erlc into a separate directory. Run erl +S 1:1 -noshell -pa with each output directory separately and pass the text of [probes.eval](probes.eval) to -eval. [Original OTP](otp-probe/results.log), [C# before](before-probe/results.log) and [C# after](after-probe/results.log) agree on the exercised boundaries, floats, fallback values, captured predicates and function_clause. All three C# files match their respective pre-move bytes. All three differ from erlc output. This comparison uses ordinary source compilation, without release profiles.

[Normalized instruction diagnostics](probe-diagnostic.json) use the reader in rank-opcode-differences.eval and normalize source path strings. Fifteen of 18 function keys match. In each calc/1, C# repeats a tuple tag test and extraction on guard failure, keeps another register live and lacks the lower bound of the integer operand. See the [OTP instructions](after-probe/alder_6713.ref) and [C# instructions](after-probe/alder_6713.gen). This existing gap is an independent regression target for clause sharing and type propagation.

## Metadata

[Source admission](source-admission.json) and [resource plan verification](source-resource.json) passed. The [path and hash changes](pin-provenance.json) update four compiler file lists and ten downstream bindings. Workflow changes are limited to three checksum values. The [initial MFA check](mfa-initial.json) failed on missing paths. After [updating six paths](mfa-relocations.json) while retaining their hashes, [5,400 bindings](mfa.json) passed. [Readiness](summary-readiness.json) uses the explicit Part 2129 full report as a historical baseline, with 733 registered MFAs and no delta. No new full regression, native validation matrix or uncached 1,366-file acceptance was run for this directory change.
