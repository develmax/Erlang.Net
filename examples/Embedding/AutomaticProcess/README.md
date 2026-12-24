# Use CLR and process evaluation in one callback

Use automatic selection to combine a supported typed operation with a process-dependent operation.

## Run

Use the [pinned SDK](../../../global.json) from the repository root.

```sh
dotnet build examples/Embedding/AutomaticProcess -m:1
dotnet run --no-build --project examples/Embedding/AutomaticProcess
```

Expected standard output

```text
Sum = 12, same process = True
```

## Walkthrough

Open [Program.cs](Program.cs) and [AutomaticProcess.csproj](AutomaticProcess.csproj) side by side.

1. Create a managed process and name its callback parameter `erlangProcess`. The compiler looks for that binding when a block needs the evaluator.
2. The typed path handles `lists:sum(@inputs)` and produces the C# integer 12.
3. `self()` requires process identity. The generated code awaits the evaluator in the current process. Compare the resulting PID with `erlangProcess.Self`.
4. Check the normal exit reason. A type error in generated C# is a build error and does not trigger another evaluation strategy.

## Try a change

Rename the parameter to `context`, change `erlangProcess.Self` to `context.Self` and use `erl(context) { self() }`. The output should stay the same. Rebuild before running again and undo the edit before running the shared checks.

See [Add Erlang to an existing project](../README.md#add-erlang-to-an-existing-project) for setup outside this repository.
