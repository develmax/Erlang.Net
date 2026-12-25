# Part 2702 verification

Windows x64, .NET SDK 10.0.400, Debug, 2026-12-24. See the [guide](../../../examples/Embedding).

## Repository and standalone builds

Ran `dotnet msbuild examples/Embedding/Verify.proj -m:1` from the repository root. Repeated with only the project files, Program.cs files and Verify.proj copied to a new temporary directory outside the checkout, preserving the sample folders. Set the environment variable `ErlangNetRoot` to the checkout and ran `dotnet msbuild Verify.proj -m:1` there. Both runs returned the same six results.

```text
PASS InlineList printed 4, 16
PASS PartialMethod printed 20
PASS ExplicitProcess printed 3
PASS AutomaticProcess printed Sum = 12, same process = True
PASS DirectExpression printed 42
PASS DirectReceive printed Hello World
```

The checks also verified the runtime assembly was absent for the first two and present for the remaining four. `dotnet sln Erlang.Net.slnx list` listed all six.

## Existing projects

1. Created a fresh external directory and ran `dotnet new console -n Demo -f net10.0 --no-restore --no-update-check` and `dotnet new classlib -n Rules -f net10.0 --no-restore --no-update-check`. The CLI could not save its template cache in the sandbox but created both projects.
2. Added the guide's inline import and Program.cs item to Demo and used InlineList as its program. Ran `dotnet build Demo -m:1` and `dotnet run --project Demo --no-build`. Output was `4, 16`.
3. Added only the inline import to Rules. Replaced Class1.cs with the PartialMethod using directive and public calculator class. Ran `dotnet add Demo reference Rules`, appended `Console.WriteLine(Calculator.SumEvenSquares(numbers));` to Demo and repeated the build and run. Both builds had zero warnings and errors. Output was `4, 16` followed by `20`.

## Failure checks

- `dotnet msbuild examples/Embedding/Verify.proj -m:1 -p:ErlangPreprocessEnabled=false` failed with the expected preprocessing diagnostic.
- Copied the DirectReceive output files except Erlang.Runtime.dll into an isolated folder. Running `dotnet DirectReceive.dll` there produced a FileNotFoundException naming Erlang.Runtime.

No interactive IDE, full solution build, non-Windows or OTP parity run was performed in this part.
