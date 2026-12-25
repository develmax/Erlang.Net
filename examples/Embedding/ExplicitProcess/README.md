# Evaluate a block in a named process

Choose an explicit process when a block must use the Erlang evaluator even if a CLR shortcut exists.

## Run

Use the [pinned SDK](../../../global.json) from the repository root.

```sh
dotnet build examples/Embedding/ExplicitProcess -m:1
dotnet run --no-build --project examples/Embedding/ExplicitProcess
```

Expected standard output

```text
3
```

## Walkthrough

Open [Program.cs](Program.cs) and [ExplicitProcess.csproj](ExplicitProcess.csproj) side by side.

1. Create a managed runtime and capture a list of three C# integers. `await using` disposes the runtime after the worker completes.
2. `Spawn` supplies a process context to the asynchronous callback. Call the parameter `context` and name it explicitly in `erl(context)`.
3. The evaluator receives `@inputs` as an Erlang list. `length/1` returns an integer term. `Console.WriteLine` prints its representation.
4. Return the term from the worker. The host awaits `Completion` and checks the exit reason separately from the computed value.

## Try a change

Add `8` to the list and expect `4`. For a two-message conversation with an explicit context, see [InlineProcesses](../../InlineProcesses). Rebuild before running again and undo the edit before running the shared checks.

See [Add Erlang to an existing project](../README.md#add-erlang-to-an-existing-project) for setup outside this repository.
