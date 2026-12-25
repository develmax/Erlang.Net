# Embed Erlang in C#

Start with [InlineList](InlineList) to transform a collection. Use [PartialMethod](PartialMethod) if your source must parse as ordinary C#. For mailboxes and process identity, start with [ExplicitProcess](ExplicitProcess).

Each directory is an independent console application. The links include the source, build file, expected output and a small experiment.

| Project | Syntax | What runs | Output |
| --- | --- | --- | --- |
| [InlineList](InlineList) | `erl { ... }` | Typed CLR loop over a captured list | `4, 16` |
| [PartialMethod](PartialMethod) | `[Erlang("...")]` | Roslyn-generated C# method | `20` |
| [ExplicitProcess](ExplicitProcess) | `erl(context) { ... }` | Evaluator in the selected process | `3` |
| [AutomaticProcess](AutomaticProcess) | `erl { ... }` with `erlangProcess` in scope | Typed sum, then process lookup | `Sum = 12, same process = True` |
| [DirectExpression](DirectExpression) | `begin ... end.` | Direct preprocessor and evaluator | `42` |
| [DirectReceive](DirectReceive) | `receive ... end.` | Mailbox loop and graceful exit | `Hello World` |

## Add Erlang to an existing project

### 1. Prepare the build

Use the [.NET SDK pinned here](../../global.json) (10.0.400) and a source checkout containing [Erlang.Inline.targets](../../build/Erlang.Inline.targets). This setup builds the tools from source. Keep the checkout available on developer machines and CI. Pin the same revision in both places. No editor extension, comment marker or separate Erlang installation is required for these builds.

These instructions cover SDK-style projects targeting `net10.0` with implicit usings enabled. Keep the existing SDK, output type and entry point. For a web application, test project or library, place the example logic inside a method and register that file instead of replacing the entry point. Check framework compatibility before adding project references to older or multi-targeted projects.

Set `ErlangNetRoot` to the absolute checkout directory containing `build` and `src`. Use one of the following in the shell that starts the build.

PowerShell

```powershell
$env:ErlangNetRoot = (Resolve-Path 'D:\src\Erlang.Net').Path
```

Bash

```sh
export ErlangNetRoot="$HOME/src/Erlang.Net"
```

Alternatively, if your repository vendors the checkout, set the property **before** the import inside the consuming project. Adjust the relative path to match your layout.

```xml
<PropertyGroup>
  <ErlangNetRoot>$(MSBuildProjectDirectory)/../vendor/Erlang.Net</ErlangNetRoot>
</PropertyGroup>
```

### 2. Add one inline file

To follow along from scratch, run `dotnet new console -n Demo -f net10.0` outside the checkout and enter `Demo`. For an existing project, open its `.csproj`. Insert this directly before `</Project>`.

```xml
<ItemGroup>
  <ErlangInline Include="Program.cs" />
</ItemGroup>
<Import Project="$(ErlangNetRoot)/build/Erlang.Inline.targets" />
```

In a fresh console project replace `Program.cs` with the following code.

```csharp
List<int> numbers = [1, 2, 3, 4, 5];
var squares = erl { [X * X || X <- @numbers, X rem 2 =:= 0] };
Console.WriteLine(string.Join(", ", squares));
```

Run from the project directory.

```sh
dotnet build -m:1
dotnet run --no-build
```

Expect `4, 16`. Change the input, rebuild and run again. For more files, use a list such as `<ErlangInline Include="Program.cs;Services/Pricing.cs" />`. Leave the SDK's default compile items enabled. The target replaces registered inputs with generated C# before compilation.

### 3. Pick the integration for your code

**A partial method in an ordinary C# file.** Keep the inline import. Omit the `ErlangInline` item for files that only use attributes. Copy [Calculator.cs](PartialMethod/Calculator.cs) into the project. Call `Calculator.SumEvenSquares(numbers)` to return 20. In a class library, make the class public and reference the library from the caller. The generator belongs in the project that declares the method.

**A process inside an inline file.** Keep both entries from step 2 and add this item group before the import.

```xml
<ItemGroup>
  <ProjectReference Include="$(ErlangNetRoot)/src/Compiler/Erlang.Compiler/Erlang.Compiler.csproj" />
</ItemGroup>
```

Replace the console code with [ExplicitProcess/Program.cs](ExplicitProcess/Program.cs) and expect `3`. Create a runtime, spawn an async callback and pass its context to `erl(context)`. To try automatic selection, use [AutomaticProcess/Program.cs](AutomaticProcess/Program.cs) with the same project file. The compiler tries typed emission first. Unsupported constructs can fall back to evaluation when `erlangProcess` is available. C# type errors after emission still fail the build. Use an explicit context when Erlang semantics matter.

**Direct syntax with a terminating period.** Use a separate project. Replace the entire integration from step 2, including any extra compiler reference from above, with this configuration.

```xml
<PropertyGroup>
  <ErlangExplicitHybridOnly>true</ErlangExplicitHybridOnly>
</PropertyGroup>
<ItemGroup>
  <ProjectReference Include="$(ErlangNetRoot)/src/Compiler/Erlang.Compiler/Erlang.Compiler.csproj" />
  <ProjectReference Include="$(ErlangNetRoot)/tools/Build/Erlang.Tool/Erlang.Tool.csproj" ReferenceOutputAssembly="false" />
  <ErlangHybrid Include="Program.cs" />
</ItemGroup>
<Import Project="$(ErlangNetRoot)/build/Erlang.Net.targets" />
```

Copy [Program.cs](DirectReceive/Program.cs) and [GreetingProtocol.cs](DirectReceive/GreetingProtocol.cs) into the project. Register only Program.cs as ErlangHybrid, then build and run. Expect `Hello World` followed by normal exit. The explicit-only property keeps unrelated C# files out of this preprocessor. For a smaller first step use [DirectExpression](DirectExpression).

## Troubleshooting

| Symptom | Check |
| --- | --- |
| MSBuild cannot find an import | Confirm the root points at the checkout and is visible to the IDE or CI process. Restart the IDE after changing its environment. |
| C# reports errors at `erl` | Check the file path in `ErlangInline`, the import and `ErlangPreprocessEnabled`. Use a semicolon after the block and omit the Erlang period inside it. |
| An attribute or runtime type is missing | Add `using Erlang;` for those names and check the matching project configuration. The namespace import alone does not enable syntax. |
| The build succeeds but the editor shows errors | Use the [editor instructions](../InlineErlang/README.md) for mixed files. Attribute-only files remain valid C# without a mixed editor. |
| A process exits unexpectedly | Inspect the worker's completion reason. Check tuple arity, atom tags and timeouts. |

Inspect `obj/Debug/net10.0/inline` for rewritten blocks and `obj/Debug/net10.0/erlang` for direct forms. For partial methods, run `dotnet build -t:Rebuild -p:EmitCompilerGeneratedFiles=true` and look under `obj/Debug/net10.0/generated`. Edit only the original source.

## Verification

From the repository root, restore, build and execute all six projects with one command.

```sh
dotnet msbuild examples/Embedding/Verify.proj -m:1
```

The verifier checks runtime assembly presence or absence, limits execution time, requires successful exit and compares standard output with the table above. Each project keeps its captured output under `obj/Debug/net10.0/actual.txt`. The two typed examples still build the compiler as tooling. They do not deploy the Erlang runtime.
