# Inline Erlang in C#

Use this opt-in integration from a source checkout with the SDK pinned in [global.json](../../global.json). The pure example produces a CLR application without Erlang assemblies in its output. The second example uses an Erlang process, its PID, its mailbox and OTP I/O.

## 1. Build the first example

From the repository root, run the following commands.

```sh
dotnet build examples/InlineErlang -m:1
dotnet run --project examples/InlineErlang --no-build
```

Expect these six lines.

```text
4, 16
20
7
Error
808
20
```

Open [Program.cs](Program.cs). Work through one assignment at a time.

1. C# creates a list. In `erl { [X * X || X <- @numbers, X rem 2 =:= 0] }`, the capture `@numbers` reads the list. The generator takes one item at a time, the filter keeps even numbers, and the projection squares them. C# receives a typed list.
2. The second block binds an intermediate Erlang variable, then sums the squares. When `lists:sum` directly encloses a comprehension the generated loop adds each accepted result to a running total.
3. The order example uses a CLR extension to Erlang syntax. `O.Id` reads a property of [Order](Order.cs). The compiler checks the property names and types. Change the threshold to 1500 and replace `Single()` with `Count()` to see the empty result.
4. The case expression matches an integer, binds a variable and evaluates a guard. The wildcard supplies a default. Use exhaustive patterns.
5. The expression `@twice(@status)` invokes a CLR delegate. Its exceptions and side effects follow C# rules.
6. [Calculator.cs](Calculator.cs) shows the ordinary C# alternative. The incremental generator implements a static partial method using its attribute text. A parameter named `numbers` is available as `Numbers` there. Use a top-level static partial class and a distinct name for each parameter.

## 2. Add the integration to another project

For a project two directories below this repository's root, add the following inside the project element. Adjust the import path for any other location.

```xml
<ItemGroup>
  <ErlangInline Include="Program.cs" />
</ItemGroup>
<Import Project="../../build/Erlang.Inline.targets" />
```

Use a separate project from the legacy HelloHybrid preprocess target. Register each mixed file once. Keep the C# semicolon after the closing brace. Write Erlang expressions inside the block without a trailing period. C# strings and comments are outside the Erlang grammar. The original [HybridBasics](../HybridBasics) project still demonstrates the direct dot-terminated syntax.

The target creates a Roslyn semantic model using project sources and reference assemblies. It masks inline blocks while resolving names and sends the block contents to the existing Erlang parser. The resulting C# and local binding maps are under `obj/Debug/net10.0/inline`. Avoid using `_name` and `@name` together in one block.

## 3. Choose a process when you need one

```sh
dotnet run --project examples/InlineProcesses
```

[InlineProcesses.csproj](../InlineProcesses/InlineProcesses.csproj) adds the compiler and runtime dependency. In [Program.cs](../InlineProcesses/Program.cs) follow the message through the process.

1. Create a runtime and spawn an async callback. Its argument is the process context.
2. `erl(context) { ... }` requests the Erlang evaluator explicitly. The process waits for the matching tuple. A C# string captured as `@prefix` becomes a character list. Supported captures also include terms, integers, booleans and integer sequences.
3. `runtime.Send(worker, ("hello", "World"))` converts the tag to an atom and the payload to a string. The single-string overload sends a one-element tuple.
4. `io:format/2` prints `Hello World`. The worker signals completion of the print and enters a second receive. Only then does the host send `runtime.Send(worker, "stop")`. The worker matches `{stop}`, returns `ok` and exits normally. The host checks the exit reason.
5. [CaptureChecks.cs](../InlineProcesses/CaptureChecks.cs) shows automatic routing. A block without an explicit context tries CLR generation first. If the emitter rejects a construct and a variable named `erlangProcess` is in scope with the runtime referenced, the compiler can emit an awaited evaluator call. Choose an explicit context for OTP semantics. C# type errors after emission do not trigger a retry.

## 4. Debug and refactor

Build Debug before opening the source in an editor. Use the managed .NET debugger on the console application. Set a breakpoint on the C# assignment or the line containing `io:format` in the receive clause. The debug build emits mapped call sites. At a call, inspect `__erlBindings` to see the Erlang variables in scope. Release omits this call instrumentation. The current mapping covers source statements and evaluator calls. It does not give every Erlang subexpression its own stepping location.

Open a file containing `erl { ... }` or `erl(context) { ... }`. Both editors select mixed editing automatically on open. No marker comment is needed. Reopen the document after adding the first block or removing the last one. Keep the MSBuild item for compilation.

In Visual Studio, the mixed editor asks Roslyn to classify a temporary copy of the document in its project. It replaces each embedded expression with a placeholder and preserves character positions and line endings. The Erlang classifier handles the original blocks. C# colors appear asynchronously and can be approximate for members whose type depends on a block result. The mixed editor still lacks full live C# diagnostics and IntelliSense. Build to check C# errors.

Keep regular C# files such as [Calculator.cs](Calculator.cs) in C# mode. The extensions recognize Erlang expressions in `[Erlang("...")]`, including verbatim and triple-quoted strings. Other strings retain their normal color. The classifier works on source text, so complex escape sequences can differ from the decoded compiler input.

VS Code offers same-file references, definition and rename from an `@capture`. Trust the sample folder, save and rebuild before navigation. Stale maps are ignored. The Visual Studio extension uses Roslyn's project workspace for simple identifier completion and Quick Info. The VS Code extension sends its projection to the bundled local language server. Its C# context includes standard .NET references and up to 24 nearby C# files, each limited to 64 KiB on disk. This does not load the entire solution. For the isolated Windows profile, follow the [extension staging instructions](../../docs/validation/part-2701/README.md).

### Try completion and hover

Open Program.cs and press Ctrl+Space at the following positions. Hover over the identifier to check its type or signature.

| Position | Expected suggestion | Hover example |
| --- | --- | --- |
| After `Console.` | `WriteLine` | The selected overload of `Console.WriteLine` |
| After `@` in the first block | `numbers` | `List<int> numbers` |
| After `O.` in the selector | `IsPaid` | `bool Order.IsPaid` |
| After `lists:` | `sum` | `lists:sum(List)` and OTP documentation |

The editor extensions are optional for compilation. The OTP catalog describes exported functions, including functions outside the native CLR subset. Only the build verifies support for the selected execution mode. Member lookup on generator elements currently recognizes simple `O <- @orders` bindings. Nested scope analysis, live diagnostics, parameter tracking, automatic imports and cross-file refactoring remain incomplete. No completion provider executes the embedded expressions.

## 5. Verify and measure

```powershell
pwsh -File tests/Erlang.Hybrid.Tests/verify.ps1
dotnet run -c Release --project tests/Erlang.Hybrid.Tests -- bench
```

The verification script also needs Node.js to test editor maps. The benchmark checks the same result for a C# loop, a LINQ query and the inline implementation. Each sample uses 1,000 calls over 10,000 integers after warmup. It prints elapsed time and allocated bytes per call.

For Windows editor checks follow the [host test instructions](../../docs/validation/part-2701/README.md).

## Scope

The typed subset uses checked CLR numeric operations and CLR equality. It supports single and nested list generators, tuple patterns, repeated variables, filters, selected arithmetic, tuples, property reads, simple case patterns and guards, and local bindings. Overflow throws. It does not implement arbitrary-precision OTP arithmetic, full term ordering, all pattern forms or all guard semantics. Arithmetic failures in typed guards select the next alternative. Choose the runtime for those semantics. The raw inline scanner targets ordinary C# files and basic Erlang literals. Triple-quoted Erlang strings, sigils and complex conditional compilation across blocks are outside the tested scope. No packages or extensions are published by these commands.
