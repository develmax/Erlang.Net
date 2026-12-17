# Part 2583 — Shared match columns and integer guard facts

The direct C# compiler now shares matching work for eligible function heads. Source baseline `3504f7ab72938a4f9ea5a4675abca09a49eddade` has the same Git tree as Part 2582. The read-only reference is Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. See [source hashes](inputs.json), [compiler and test identities](comparison.json) and [binding hashes](bindings.json).

## Algorithm and scope

- [Match columns](../../../src/Compiler/Erlang.Compiler/Compilation/Emission/Dispatch/Columns/BeamModuleCompiler.MatchColumns.cs) follow the recursive decomposition in `beam_core_to_ssa.erl` at match, partition, match_var, group_value, match_clause and new_clauses. Rows bind their own variables to shared values. The compiler tests shape, extracts fields and visits remaining columns. Repeated bindings still require equality. A homogeneous column of disjoint literals can use a sorted selection table. Clauses with the same literal keep source order. A failed constructor leaves its group. A failed guard can try the next row.
- [Integer facts](../../../src/Compiler/Erlang.Compiler/Compilation/Optimization/Arithmetic/BeamModuleCompiler.CheckedIntegerOrderTests.cs) replace a separate adjacent-test rewrite and an X-only annotation scan. The new pass uses the incoming X or Y interval in a comparison, updates it on successful fallthrough and annotates arithmetic operands. It follows `beam_ssa_type:infer_relop`, `beam_bounds:infer_relop_types` and `beam_jump:is_lt_to_is_ge`. Unproven term ordering stays strict. Labels and unmodelled operations end the proof.
- [Frame allocation](../../../src/Compiler/Erlang.Compiler/Compilation/Optimization/Frames/BeamModuleCompiler.LeafFrameRegisters.cs) now uses the existing arithmetic classification on branches as well as linear paths. The register planner computes live sets on success and failure, checks initialized GC roots and requires every local exit to belong to the frame. See `beam_ssa_pre_codegen` at find_yregs, live_intervals, reserve_xregs and linear_scan.
- This is a subset of the OTP passes. Calls, exceptional regions, receive paths, closures, comprehensions and already prechecked entries retain their existing lowering where a shared frame is not proved. Nested aliases, projections used only on one arm and competing destinations still need work. There is no selection by module name, fixture constants, reference output or file identity.

## Whole Windows files

The [58 paths](scope.txt) are unchanged from [Part 2582](../part-2582-compiler-layout/README.md). The 17 candidates and 41 controls have separate lists. The parent used its saved generated images. Both changed compilers reran the full sample from pinned inputs with two workers, fresh output directories and no compilation-result reuse. The corpus invocation was `dotnet Erlang.BeamCorpus.dll <installed> <output>/report.json <public-key-generated> <pinned-inputs-full> --modules-file scope.txt --jobs 2` with `ERLANG_BEAM_CORPUS_SAVE_ALL=1`. An independent read of every generated and reference file verified all three sets of statuses.

| Comparison against OTP | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](../part-2582-compiler-layout/after/receipt.json) | 41 | 17 | 0 | 0 | 196.614 |
| [Intermediate](after/receipt.json) | 41 | 17 | 0 | 0 | 199.089 |
| [Final](final/receipt.json) | 41 | 17 | 0 | 0 | 203.232 |

Both comparison exits were 1 because 17 images differed. [Per-file SHA-256 values](images.json) show five changed outputs and no gained or lost whole-file matches. [Final report](final/report.json). This sample cannot establish the current count across 1,366 files.

## Instructions and execution

- [Instruction results](instructions.json) use the reader and normalization from `tools/Validation/Erlang.BeamCorpus/rank-opcode-differences.eval`. The 17 candidates had 723 then 724 matching functions among 2,151 reference functions. The new match is `xref_base:current_default/2`. No previously matching function was lost. There were 2,067 emitted functions and 19 changed instruction listings. The final comparison reused the same reference and parent disassemblies.
- [Windows ERTS](native/results.json) loaded all 17 candidate images in isolated processes and called module_info. [Option tests](argument-test/options.eval) exercised all four defaults, updates, original-state preservation and invalid-option behavior in xref_base.
- In separate processes [the compiler driver](compiler-driver/run.eval) replaced one of beam_core_to_ssa, beam_types, erl_lint or v3_core at a time. Each compiled pattern_matrix from parsed forms, loaded the result and invoked four branches. [All 12 results](compiler-driver/results.json) agreed on the output digest and returned values across OTP, parent and final images. These tests cover a single input and selected behavior.

## Independent fixtures

The [probe sources](source) exercise changed names, integers, bounds, tuple arities, tag selection, aliases, repeated variables, overlaps, guard failure and exceptions. [Additional cases](boundary/column_boundaries.erl) cover lists, improper tails, large integers, exact numeric keys and nested patterns. The source compiler was called with the source text and basename. The C# default uses deterministic output. Run `erlc +deterministic -o <empty-output> *.erl` in the probe source directory for the matching configuration. The separate original default erlc comparison remains recorded. Its path and options changed CInf, Dbgi and Line even when the Code chunk agreed.

| Measurement | Parent | Final |
| --- | ---: | ---: |
| Entire deterministic files against erlc | 0/4 | 3/4 |
| Entire files against original default erlc | 0/4 | 0/4 |
| Functions after normalizing only location paths in the reader output | 18/33 | 26/33 |

The three small deterministic images match byte for byte. The wider matrix still differs in Code, Attr and Type. [Complete comparison](comparison.json). These sources are outside the Windows corpus. [Behavior checks](probes.eval) compared 2,774 outcomes by their serialized term digest and asserted the original three examples independently. [Boundary checks](boundary/check.eval) compared the full serialized values from 3,381 more calls. The malformed input remained rejected. No generated BEAM is used as a compiler input.

## Validation and recovery

- SDK 10.0.400 builds used `dotnet build <project> --no-restore -m:1 -p:BuildProjectReferences=false -p:UseSharedCompilation=false -o <isolated-output>` for Erlang.Compiler and Erlang.Tests. Dependencies were already available locally. The compiler and harness built with zero errors or warnings. [Original logs](logs.json) retain the earlier type-name ambiguity, the first diagnostic script variable collision and style output. Compilation and tracing used separate PowerShell processes after an assembly-load collision.
- The [permanent regression](../../../tests/Erlang.Tests/Compiler/Beam/BeamCheckedIntegerOrderChecks.cs) failed on the [parent](parent.json). Shared projections alone left an extra frame and the [first check](first-check.json) failed. Extending the frame proof fixed that case. Initial broader validation caught a changed list retry frame and misplaced entry check in calling functions. [Guard failure](focused-0.json) and [module failure](focused-single.json) led to a conservative frame boundary. No existing test or time limit changed.
- Ran `dotnet Erlang.Tests.dll --report <report> --case <name> ...` for [364 distinct tests](selected-tests.txt). The [three priority checks](final-checks/focused-0.json) and groups of [180](final-checks/focused-1.json) and [180](final-checks/focused-181.json) passed. The [standalone protected-try check](final-checks/focused-361.json) timed out at 15.456 seconds while the corpus was active. Restored the two whole-module tests to their previous shared process after the corpus with [unchanged DLLs and no competing dotnet process](final-checks/isolated-run.json). [Both passed](final-checks/isolated.json), protected-try in 2.322 seconds. This gives 364 distinct passes with the timeout preserved.
- The repository style check flagged GeneralEmitter. Applied the SDK formatter and checked all six touched C# files. The [post-build difference](indent.json) consists of leading spaces on 55 lines. Line count and all non-indentation bytes on those lines are unchanged. Revalidated [source admission](final-admission.json), [resource manifest](final-resource.json) and [5,400 evidence bindings](final-mfa.json). Workflow changes are limited to dependent hashes.
- [Readiness](summary-readiness.json) uses the historical Part 2129 full managed snapshot for the comparison. No registered MFA changed. Full project regression, the native matrix and uncached whole-corpus acceptance remain outstanding for the connected package.
