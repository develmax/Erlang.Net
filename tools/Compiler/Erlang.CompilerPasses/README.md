# Reproducing the compiler passes

Erlang.CompilerPasses translates reachable functions of OTP 29.1.1 into C# methods at development time. A regular build compiles the [checked-in methods](../../../src/Compiler/Erlang.Compiler/Compilation/Passes/Generated/). Users compiling Erlang files need neither the generator nor a running Erlang VM for this path.

## Inputs

Use SDK 10.0.400 and the pinned OTP commit `ad05823719d77c8faee87348ea39513d4e2f99c5`. The [manifest](inputs.sha256) covers 85 Erlang sources, 17 headers and two documentation files. [PassSources](PassSources.cs) verifies the normalized input digests and restricts header lookup to the declared inputs.

1. Choose a fresh scratch directory for `$inputRoot`. Put the 98 entries prefixed by `source/` there from a Git archive of the pinned commit, retaining their paths under `source/lib/`. Use binary-safe extraction.
2. Put the six entries below under `$inputRoot/generated-inputs/` using their basenames. They come from the Windows OTP 29.1.1 source distribution. The second copy of `file.hrl` belongs to the generated include path. The [source inventory](../../../docs/validation/part-2593-compiler-passes/translation/origins.json) records all 104 original byte hashes.
3. Choose a new directory for `$stage` outside the input tree. Run the following commands at the repository root.

| Windows release directory | Files |
| --- | --- |
| `lib/compiler-10.0.6/src` | `beam_opcodes.erl`, `beam_opcodes.hrl` |
| `lib/stdlib-8.1/src` | `erl_parse.erl`, `swar_ascii.hrl`, `unicode_util.erl` |
| `lib/kernel-11.0.4/include` | `file.hrl` |

```powershell
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
foreach ($folder in 'src', 'tools', 'tests', 'examples', 'benchmarks') {
    New-Item -ItemType Directory -Path (Join-Path $stage $folder) | Out-Null
}
dotnet run --project tools/Compiler/Erlang.CompilerPasses -- $inputRoot "$stage/src"
dotnet run --project tools/Build/Erlang.Style -- --write $stage
git diff --no-index -- src/Compiler/Erlang.Compiler/Compilation/Passes/Generated "$stage/src"
```

The measured closure contains 7,191 functions in 137 files. Large partial classes split between methods. Review differences together with source, option and dependency changes. Retain upstream notices and the [OTP license](../../../licenses/OTP-LICENSE.txt).

## Compilation boundaries

[PassClosure](PassClosure.cs) starts from the driver, transforms, validators and assembler. It follows local and remote calls, function captures and dynamic entry points. [PassWriter](PassWriter.cs) lowers pattern matching, branching, exceptions, comprehensions and tail calls. Per-compilation primitives operate on Erlang terms. [BeamPassCompiler](../../../src/Compiler/Erlang.Compiler/Compilation/Passes/BeamPassCompiler.cs) sequences these methods with the option gates from `compile.erl`. Both profiled and unprofiled BEAM calls use this driver.

The bootstrap macro `MERL_NO_TRANSFORM` applies only when reading the transform provider itself. A release source requesting the transform runs the translated provider on its forms. The hosted transform interface also accepts explicitly selected providers returning Erlang forms. An unavailable transform fails compilation. Core transforms are limited to the exports in the translated closure. Host primitives model the Windows compiler environment. Library backend selection and managed MFA registration remain separate.

## ASN.1 and external transforms

Use a separate input tree for [asn1.sha256](asn1.sha256). Stage the pinned source files and headers under `source/lib/asn1` and the matching generated `asn1ct_eval_ext.erl` and `asn1ct_rtt.erl` under `generated-inputs`. Run `dotnet run --project tools/Compiler/Erlang.CompilerPasses -- <input> <empty-output> --asn1` and apply the same layout step. Compare with [the ASN.1 pass directory](../../../src/Compiler/Erlang.Compiler/Compilation/Passes/Asn1/Generated/). The 21 modules expose dynamic codec calls, so start traversal from all exports. The version macro comes from the pinned targets and vsn.mk. The generated 35 files implement 1,551 functions.

`Asn1Compiler.Generate` takes a logical path, a private source dictionary including imported schemas and OTP options. It returns generated files for the caller to compile. The corpus adapter preserves the release options when handing off to the Erlang compiler. A standalone BER example uses `Erlang.BeamCorpus --generate-asn1 Packet.asn1 out`.

`erlang compile-beam input.erl output.beam -pa providers -pz dependencies` runs BEAM transforms from trusted directories. Each -pa prepends and each -pz appends. Only supply trusted compiler plugins. Providers and dependencies use a private runtime. The first remote call can load a computed module name. Initialization runs before publication, and a failed callback leaves the module unavailable. See the [loader cases](../../../docs/validation/part-2596-transform-loading/README.md).
