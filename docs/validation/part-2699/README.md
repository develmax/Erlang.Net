# HybridBasics verification on Windows x64

2026-12-24. Local source baseline `89eb71df9`, reviewed against main `4bb786ec1` for the compiler, runtime, example dependencies and build targets. SDK 10.0.400, Debug, net10.0. No external Erlang installation was used.

```powershell
$env:DOTNET_PROCESSOR_COUNT = '2'
$env:DOTNET_DefaultStackSize = '2000000'
dotnet build examples/HybridBasics -m:1
dotnet run --project examples/HybridBasics --no-build
dotnet build examples/HybridBasics -m:1 -t:VerifyFailures
dotnet build examples/HelloHybrid -m:1
dotnet run --project examples/HelloHybrid --no-build
```

Both ordinary builds passed without warnings or errors. Both default runs printed `Hello World` and exited with code 0. The final verification build used the default analyzer settings and reported the following results.

```text
PASS expression printed 42 and exited normally.
PASS message printed 49 and exited normally.
PASS greeting printed Hello World and exited normally.
PASS default printed Hello World and exited normally.
PASS missing runtime rejected.
PASS unprocessed receive rejected.
```

The runtime probe failed with FileNotFoundException for Erlang.Runtime. The disabled build reported CS1002 at the embedded receive in Greeting.cs. The three generated sources each contained one call to Execution.EvaluateAsync. The focused Erlang.Style check for the sample and formatter entry point reported zero files needing formatting. Local links in the example README resolved.

During development a compiler build exhausted memory. Limiting parallelism and temporarily disabling analyzers allowed the first run. An early negative probe changed the intermediate directory for dependency projects and failed on missing references. The final probe scopes that setting to the example and checks for a source diagnostic.

No full repository gate, hosted CI, other OS, performance comparison or OTP differential suite was run. No changes to registered functions or runtime semantics.
