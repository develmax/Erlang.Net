# Compiler and runtime guide

## Run both outputs

Continue in `artifacts/quickstart` after the [README example](../README.md#quick-start). This small console project reuses the [differential test host](../tools/Validation/differential/Host.cs). The SDK includes `answer.g.cs` automatically. The project reference brings in the compiler, runtime and managed OTP dependencies from the same checkout.

```powershell
Copy-Item ../../tools/Validation/differential/Host.cs .
@'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../../src/Compiler/Erlang.Compiler/Erlang.Compiler.csproj" />
  </ItemGroup>
</Project>
'@ | Set-Content Demo.csproj
dotnet build Demo.csproj -c Release -m:1 -p:RunAnalyzers=false -p:UseSharedCompilation=true
dotnet bin/Release/net10.0/Demo.dll beam answer
dotnet bin/Release/net10.0/Demo.dll clr answer
Set-Location ../..
```

Expect `ETF g2Eq` twice. The host prints the Erlang External Term Format as Base64. Here the three bytes are 131 (version), 97 (small integer) and 42 (value). Each invocation starts a new process. Both execute on .NET.

## Erlang to BEAM

`compile-beam INPUT.erl OUTPUT.beam [otp-lib-path] [-pa directory] [-pz directory]`

The [CLI](../tools/Build/Erlang.Tool/Program.cs) calls the [compiler passes](../src/Compiler/Erlang.Compiler/Compilation/README.md) to preprocess source, transform forms and emit instructions and BEAM chunks. Use the OTP installation's `lib` directory for application headers. Put it before any code paths. For transform lookup, `-pa` prepends and `-pz` appends a directory. Keep the Windows x64 native zlib library alongside the compiler for compressed sections.

Ordinary file compilation uses deterministic defaults. Reproducing release bytes also depends on the source tree, paths, options and metadata. Follow the [corpus instructions](../tools/Validation/Erlang.BeamCorpus/README.md) for that experiment. To check a single output independently with OTP 29.2.1 installed, run `erl -noshell -pa . -eval 'erlang:display(answer:value()), halt().'` from the directory containing `answer.beam`.

## BEAM on .NET

In `beam` mode the host reads each named file from the working directory. Pass module names without extensions, dependencies first and the entry module last. The host registers OTP providers and calls `PrepareBeam` with an explicit dependency selection. Ordinary images go through `PublishPreparedBeam`. An image with `on_load` must pass initialization before publication.

The host spawns a process and calls the last module's exported `value/0` through the registry. Check imports and provider selection if preparation fails. A refused load is a separate outcome from an exception in the function. The sample allows the named dependencies plus `application` and `erlang`. See [runtime selection](RUNTIME_LIBRARY_SELECTION.md) for original BEAM and managed implementations of library modules.

## Erlang to C#

`compile INPUT.erl OUTPUT.g.cs [otp-lib-path]`

Match the filename to the module name. `CompileModuleFile` resolves relative headers, expands macros and runs supported transforms and lint. The same library search applies to `compile` and `compile-beam`.

For `-include_lib`, set `ERL_LIBS` to the parent directories of your applications. Separate roots with `;` on Windows or `:` on Unix. Passing the optional library path argument overrides the environment and accepts the same list syntax. Explicit release profiles continue to use only their configured inputs.

```powershell
$env:ERL_LIBS = 'C:\project\lib;C:\shared\lib'
erlang compile sample.erl sample.g.cs
erlang compile-beam sample.erl sample.beam
```

Local include paths come first. For each application, the first root with a usable code path wins. Versions compete within each root (1.10 wins over 1.9). A single explicitly supplied source root still works before building its ebin.

An archive such as `garden-2.ez` can supply `garden/ebin` or `garden-2/ebin`. OTP 29.1.1 EPP opens `garden/include/settings.hrl` at `garden-2/include/settings.hrl` beside the archive. A header stored only inside the archive fails, even if a later root has a usable copy.

The string API `CompileModule` expects preprocessed input.

The generated source constructs syntax trees for evaluation by the runtime. Build it into the consumer assembly. In `clr` mode the host finds `Erlang.Generated.ErlangModule_answer`, registers it and calls the same export. Rebuild after regenerating the source. For MSBuild integration see [HelloHybrid](../examples/HelloHybrid) and [the integration project](../src/Integration/Erlang.CSharp.MSBuild).

## SDK selection

The repository pins 10.0.400. To reproduce the quick start with SDK 10.0.404 as in the Windows differential setup, run the following from the checkout root before starting, only if you have no existing local override. This scopes SDK discovery to commands launched under `artifacts`.

```powershell
New-Item -ItemType Directory -Force artifacts | Out-Null
New-Item -ItemType File -Path artifacts/global.json -Value '{"sdk":{"version":"10.0.404","rollForward":"disable"}}'
```

## Build and test

From the checkout root with the [pinned SDK](../global.json), use the executable test harness. It writes a JSON report and signals failures through its exit code.

```powershell
dotnet build Erlang.Net.slnx -m:1
dotnet run --project tests/Erlang.Tests --no-build -- artifacts/tests.json
dotnet run --project examples/HelloHybrid --no-build
```

For the Windows [differential runner](../tools/Validation/differential/README.md), use Python 3.12, OTP 29.2.1 and locally packed tool and consumer packages from the same revision. Its [profiling companion](../tools/Validation/differential/profile/README.md) measures selected workloads separately.

## Validation scope

These are recorded checkpoints. The quick start exercises one export.

- **P0 — file input.** The [installed CLI](changelog/0216.md) generated six C# modules covering plain source, relative and nested headers, library lookup, conditionals and a transform. All six built and returned the reference terms. The [focused test report](validation/part-2604/tests.json) covers four selected tests.
- **P1 — execution.** The [29-input comparison](validation/part-2605/table.md) includes 23 valid inputs (one expected load refusal) and six invalid inputs. The strict run exited **1**.

| Path | Matching outcomes on valid inputs | Matching compile rejections |
| --- | ---: | ---: |
| Generated BEAM on OTP ERTS | 23/23 | 5/6 |
| Generated BEAM on .NET | 19/23 | No image to run |
| Generated C# on .NET | 18/23 | 6/6 |

All 23 generated images matched the reference bytes. For example, `tinyapp` returned the expected term on ERTS but failed on both .NET paths. The [audit](validation/part-2605/audit.md) discusses imports, basename handling, ports and application loading.

- **P2 — profiling.** The [repeat comparison](validation/part-2606/table.md) retained the same differences. The [profile](validation/part-2606/profile.md) measured three trials each for four matching zero-argument functions. Compilation, registration and calls have different costs. These samples do not establish general performance or direct native lowering.

The [Windows OTP 29.2.1 comparison](validation/part-2641/README.md) covers 1,366 complete BEAM files. The target compiler passes matched 1,201 shipped images. A separate reproduction profile matched all 1,366. The C# driver generated, compiled and initialized all 1,366 definitions and checked four direct calls. [Runtime coverage](validation/part-2643/README.md) is limited to the scenarios exercised. Bidirectional interop and Visual Studio integration remain outside these results.
