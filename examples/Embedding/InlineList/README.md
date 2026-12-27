# Square even numbers in a C# list

Use a small Erlang expression when the surrounding method already has typed C# data. No process is created.

## Run

Use the [pinned SDK](../../../global.json) from the repository root.

```sh
dotnet build examples/Embedding/InlineList -m:1
dotnet run --no-build --project examples/Embedding/InlineList
```

Expected standard output

```text
4, 16
```

## Walkthrough

Open [Program.cs](Program.cs) and [InlineList.csproj](InlineList.csproj) side by side.

1. Create a `List<int>` in C#. The `@` in `@numbers` tells the inline compiler to resolve the local variable at the call site.
2. Read the comprehension from the generator `X <- @numbers`. It binds each element to `X`. The filter `X rem 2 =:= 0` keeps 2 and 4.
3. For each match, `X * X` produces a square. `||` separates the projection from the generator and filter.
4. Keep the semicolon after `}`. The build replaces the block with typed C# and `string.Join` consumes the result directly.

## Try a change

Add `6` to the input and expect `4, 16, 36`. For CLR properties, delegates and pattern matching, continue with [InlineErlang](../../InlineErlang). Rebuild before running again and undo the edit before running the shared checks.

See [Add Erlang to an existing project](../README.md#add-erlang-to-an-existing-project) for setup outside this repository.
