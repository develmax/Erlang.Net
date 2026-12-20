# From Erlang source to BEAM

[CodeGeneration](CodeGeneration.cs) exposes the compiler entry points. Both ordinary Erlang input and a Windows release build use [BeamPassCompiler](Passes/BeamPassCompiler.cs). The compiler produces the instructions, sections and module identity from the input and its build options.

| Input | API | First stage |
| --- | --- | --- |
| Erlang source text | `CompileBeamModule` | In-memory source with deterministic defaults |
| Erlang file | `CompileBeamFile` | Source, includes and optional [build profile](Metadata/BeamReleaseBuildProfile.cs) |
| Source with selected transform providers | [BeamSourcePassCompiler.CompileFileAsync](Source/BeamSourcePassCompiler.cs) | The provider returns transformed forms. The compiler continues with those forms |
| BEAM assembly text | [CompileBeamAssemblyFile](Assembly/CodeGeneration.Assembly.cs) | [Assembly parsing](Passes/BeamPassCompiler.Assembly.cs) and `compile:preprocess_asm_forms/1`. An optional companion source supplies abstract forms |

## Where a decision is made

1. [Source processing](Passes/BeamPassCompiler.Source.cs) connects [source files](Passes/PassSourceFiles.cs) to the translated `epp`, `erl_scan` and `erl_parse` modules. The preprocessor selects headers in search order, expands macros and reports file transitions. Transforms run in option order. The driver checks the result with `erl_lint`.
2. The driver expands records, lowers forms with `v3_core` and applies Core optimization and transform options. Bit syntax preparation still runs when `no_copt` is set. The SSA passes establish type, alias, sharing and receive facts.
3. [beam_ssa_pre_codegen](Passes/Generated/compiler/Pass_beam_ssa_pre_codegen.cs) places frames, finds live values and assigns registers. [beam_ssa_codegen](Passes/Generated/compiler/Pass_beam_ssa_codegen.cs) emits instructions. The driver runs strong validation, then the applicable assembly passes including [beam_jump](Passes/Generated/compiler/Pass_beam_jump.cs) and [beam_trim](Passes/Generated/compiler/Pass_beam_trim.cs), then weak validation. Assembly input joins the post-codegen path.
4. The [metadata writers](Metadata/) retain build and source identities. [beam_asm](Passes/Generated/compiler/Pass_beam_asm.cs) assembles the module and computes its digests. `strip_types` removes the type section after assembly. [Erlang.BeamCorpus](../../../../tools/Validation/Erlang.BeamCorpus/) reads the reference image for comparison after compilation.

## Changing the compiler

- Reproduce an issue with a small Erlang source, a control where the precondition fails and the pinned OTP 29.1.1 compiler. Compare behavior, decoded instructions and all bytes separately.
- Check pass order and option gates against `lib/compiler/src/compile.erl`. For translated function bodies, change the [source translator](../../../../tools/Compiler/Erlang.CompilerPasses/README.md) or the relevant [term and host primitives](Passes/Terms/), then regenerate and verify. The generated directory contains the reachable Erlang functions compiled into this assembly.
- Keep application build settings in the build profile or the caller that constructs it. An include, macro, generator or option needs an independent source for its value. The compiler takes no expected module image.
- The separate `CompileModule` and [CompileModuleFile](Source/CodeGeneration.SourceFile.cs) APIs produce C# for managed execution. The file API shares preprocessing, transforms and lint and then uses [managed forms](Passes/BeamPassCompiler.Managed.cs). The CLI `erlang compile INPUT.erl OUTPUT.g.cs [otp-lib-directory]` calls the file API. Match the module name to the input basename. Include lookup searches the including file's directory, working directory, main source directory and API include directories before the library fallback for `-include_lib`. Supply the root containing application directories for that fallback. The string API starts at the managed parser without EPP, even when the source path exists. Neither API is a fallback for BEAM compilation. [Binding](Binding/), [Generated](Generated/) and [Literals](Literals/) support managed compilation and evaluation.

[Windows evidence and scope](../../../../docs/validation/part-2593-compiler-passes/README.md) records the exact inputs, generated sources, release comparison and separate runtime checks.
