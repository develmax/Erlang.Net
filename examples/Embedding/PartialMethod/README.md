# Implement a partial method with an attribute

Use this approach when a file must remain valid C# for editors and other C# tools.

## Run

Use the [pinned SDK](../../../global.json) from the repository root.

```sh
dotnet build examples/Embedding/PartialMethod -m:1
dotnet run --no-build --project examples/Embedding/PartialMethod
```

Expected standard output

```text
20
```

## Walkthrough

Open [Program.cs](Program.cs) and [PartialMethod.csproj](PartialMethod.csproj) side by side.

1. In [Calculator.cs](Calculator.cs), import `Erlang` to bring the generated attribute into scope. The project imports the Roslyn generator without registering any `ErlangInline` files.
2. Define a top-level static partial class. Declare a static partial method with its return type and parameters, ending the declaration with `;`.
3. Inside the attribute string, refer to `numbers` as `Numbers`. This is a method parameter binding. Inline `@numbers` captures belong to the block syntax.
4. The comprehension produces 4 and 16. `lists:sum` adds the results. Roslyn supplies the implementation at build time and the caller receives an `int`.

## Try a change

Pass `[1, 3, 5]` and expect `0`. To reuse this in a library, copy [Calculator.cs](Calculator.cs) into the library, make it public and keep the generator import in the library. Rebuild before running again and undo the edit before running the shared checks.

See [Add Erlang to an existing project](../README.md#add-erlang-to-an-existing-project) for setup outside this repository.
