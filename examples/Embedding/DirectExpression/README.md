# Evaluate a direct Erlang expression

Use the direct preprocessor for dot-terminated Erlang forms in a C# method.

## Run

Use the [pinned SDK](../../../global.json) from the repository root.

```sh
dotnet build examples/Embedding/DirectExpression -m:1
dotnet run --no-build --project examples/Embedding/DirectExpression
```

Expected standard output

```text
42
```

## Walkthrough

Open [Program.cs](Program.cs) and [DirectExpression.csproj](DirectExpression.csproj) side by side.

1. Register `Program.cs` as `ErlangHybrid`. The tool runs before the C# compiler and writes a generated file under `obj`.
2. Start a worker with an asynchronous callback named by its parameter `erlangProcess`. The generated call uses this process context.
3. Read `begin 40 + 2 end.` as one Erlang expression. The period ends the form. Do not add a C# semicolon after the period.
4. Print the resulting term inside the worker. The host waits for the exit reason with a five-second timeout.

## Try a change

Replace `40 + 2` with `6 * 7` and expect the same result. Continue with [DirectReceive](../DirectReceive) to wait for a message. Rebuild before running again and undo the edit before running the shared checks.

See [Add Erlang to an existing project](../README.md#add-erlang-to-an-existing-project) for setup outside this repository.
