# Embedded Erlang in C# step by step

Run a C# console app that sends `{hello, "World"}` to an Erlang process, prints **Hello World** and stops the process with `{stop}`. The three examples share one [project](HybridBasics.csproj). Each has a separate source file and runs on its own.

## 1. Build and run

Open a terminal at the repository root. Use the .NET SDK pinned in [global.json](../../global.json). The project builds the compiler and runtime from this checkout. You do not need an external Erlang installation.

```sh
dotnet --version
dotnet build examples/HybridBasics -m:1
dotnet run --project examples/HybridBasics --no-build
```

The default run prints one line and exits with code 0.

```text
Hello World
```

The first build also compiles the project dependencies. If memory is limited, see [Build troubleshooting](#build-troubleshooting). For the rest of this guide, run commands from the same directory. After editing any file, omit `--no-build` so your changes take effect.

| Command argument | File to open | New concept | Output |
| --- | --- | --- | --- |
| `expression` | [Expression.cs](Expression.cs) | Use an Erlang result in C# | `42` |
| `message` | [OneMessage.cs](OneMessage.cs) | Send a tuple and match its contents | `49` |
| `greeting` or no argument | [Greeting.cs](Greeting.cs) | Handle two messages on the same PID | `Hello World` |

## 2. Evaluate an expression

```sh
dotnet run --project examples/HybridBasics --no-build -- expression
```

Open [Expression.cs](Expression.cs). Start with these two lines.

```csharp
var answer = begin 40 + 2 end.
Console.WriteLine(answer);
```

1. `runtime.Spawn` creates an Erlang-compatible process. The callback receives its context as `erlangProcess`. Keep this parameter name because the generated code refers to it.
2. C# starts the assignment with `var answer =`. The Erlang expression starts at `begin` and ends at `end.`. The period terminates the expression. Leave the next line for C#.
3. Erlang evaluates the last expression in the block. The value that reaches C# is an Erlang `Term` representing the integer 42.
4. C# prints the term and returns it from the callback. Returning ends this process.

**Try it.** Change `40 + 2` to `6 * 9` and run `dotnet run --project examples/HybridBasics -- expression`. Expect `54`. Restore the original expression before running the automated checks.

## 3. Receive one message

```sh
dotnet run --project examples/HybridBasics --no-build -- message
```

Open [OneMessage.cs](OneMessage.cs). Read the sender near the bottom first.

```csharp
runtime.Send(process.Pid, Term.Tuple(Term.A(Demo.Square), Term.I(7)));
```

1. `process.Pid` identifies the recipient. The sender puts a tuple in its mailbox. [Demo.cs](Demo.cs) defines the tag `square`.
2. `Term.A` creates an atom and `Term.I` creates an integer. The receiver sees `{square, 7}`.
3. The embedded expression below selects the first matching message. If the mailbox has no match yet, the process waits. A message that arrives before the receiver starts stays in the mailbox until selected.

```csharp
var result = receive
    {square, Number} -> Number * Number
end.
```

4. The lowercase atom `square` must match exactly. The uppercase variable `Number` binds to 7. The expression after `->` evaluates to 49.
5. C# prints `49` and returns. One `receive` consumes one matching message.

**Try it.** Change `Term.I(7)` to `Term.I(9)`. Rebuild and run the message example. Expect `81`.

## 4. Print a greeting and stop

```sh
dotnet run --project examples/HybridBasics --no-build -- greeting
```

Open [Greeting.cs](Greeting.cs). This time the same process needs to handle two messages, so the callback runs `receive` inside a loop.

```erlang
receive
    {hello, Name} -> io:format("Hello ~s~n", [Name]);
    {stop} -> stop
end.
```

1. C# spawns the process and sends `{hello, "World"}`. The call to `Term.String("World")` builds the Erlang character list.
2. The first clause binds `Name` to that list. In `io:format/2`, `~s` inserts the string and `~n` writes a newline. Erlang prints `Hello World` and returns the atom `ok`.
3. C# signals `printed` after the expression finishes. The sender awaits that signal before sending `{stop}`. This keeps the order deterministic without a sleep.
4. The next `receive` matches `{stop}`, a one-element tuple. The clause returns the atom `stop` to C#. The distinct result lets the loop tell the two clauses apart.
5. The callback returns `ok` and exits. [Program.cs](Program.cs) awaits `process.Completion` and checks for the exit reason `normal`. The callback result and the process exit reason are separate values.
6. `await using` disposes the runtime. The five-second waits in the host bound the demo if a message never matches.

**Try it.** Replace `"World"` with `"Erlang"` in the sender. Rebuild and run the default example. Expect `Hello Erlang`. Keep the receiver unchanged.

## 5. See what the build does

1. [HybridBasics.csproj](HybridBasics.csproj) lists the three hybrid files as `ErlangHybrid`. The host and constants are ordinary C#.
2. [Erlang.Net.targets](../../build/Erlang.Net.targets) runs the preprocessor before C# compilation. It replaces the embedded expression with an awaited call to `Execution.EvaluateAsync`, passing the current process context.
3. Look under `examples/HybridBasics/obj/Debug/net10.0/erlang/` for `Greeting.g.cs`. Search for `Expr.Receive` to find the generated receive expression. Edit the original file since each rebuild can replace the generated copy.
4. Roslyn compiles the generated C# with the rest of the project. At run time the Erlang.Net runtime owns the PID, mailbox and process lifecycle.

## 6. Verify the examples

Restore any edits from the exercises first.

```sh
dotnet build examples/HybridBasics -m:1 -t:Verify
dotnet build examples/HybridBasics -m:1 -t:VerifyFailures
```

- `Verify` runs all three examples and the default command, checking output and successful exit. An unexpected exit reason makes the host fail.
- `VerifyFailures` runs `Verify` first. It then runs a copy without `Erlang.Runtime.dll` and compiles with preprocessing disabled in a separate intermediate directory. Both probes must fail for the expected reason. See [Verify.targets](Verify.targets) for the checks.

## Build troubleshooting

- **SDK selection** — If `dotnet --version` fails, check [the SDK setup](../../docs/project-guide.md#sdk-selection).
- **Limited memory** — In PowerShell, set `$env:DOTNET_PROCESSOR_COUNT = '2'` and `$env:DOTNET_DefaultStackSize = '2000000'`. Retry with `dotnet build examples/HybridBasics -m:1 -p:RunAnalyzers=false`.
- **Syntax errors around receive** — Build the project with the imported MSBuild targets. An editor that parses the original file as plain C# may flag the embedded Erlang even when the project builds.
- **Timeout** — Check the tag and tuple size on both sides. The atom `stop` alone does not match the tuple `{stop}`.

For a larger example with guards, pattern matching and separate Erlang modules, see [HelloHybrid](../HelloHybrid).
