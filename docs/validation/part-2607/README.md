# Windows OTP 29.1.1 to C# • Part 2607

Base ed886ee1c035a6b5bece7abc1c12444e76044802. Local Windows SDK 10.0.404 selected in the ignored artifacts directory. The repository SDK pin is unchanged. Both runs used the exact [release manifest](../part-2593-compiler-passes/corpus/all.txt), verified the 1,366 independent reference hashes, extracted 265 pinned files from OTP commit ad05823719d77c8faee87348ea39513d4e2f99c5 and checked 29 generated headers. The original release resolver supplied the source, profile, defines, transforms and include roots. Where the BEAM comparison uses assembly, this run uses the Erlang companion source.

[Baseline by target](baseline.csv) records 1,366 resolved inputs, 1,298 nonempty C# files and 1,298 successful single-file Roslyn emits in memory. All 68 failures preceded Roslyn. They involved documentation attributes (60), on_load declarations (6), and lost erlang qualification (erl_types and socket). The initial baseline driver did not retain the DLLs.

## Clean acceptance

[Results by target](results.csv) include the generated file and DLL hashes. The complete run resolved 1,366 sources, emitted 1,366 nonempty C# files and built 1,366 separate assemblies with Roslyn. No BEAM execution or byte comparison contributed to these counts.

The first loader process overflowed the default Windows stack in unicode_util. The independent loader now reserves 64 MiB for static initialization on a worker. It uses the same output files. This is a loader accommodation. Large generated constructors can still exhaust a default stack.

The worker initialized 1,366 of 1,366 assemblies. Direct calls to queue:reverse/1, gb_trees:lookup/2, gb_sets:is_element/2 and ordsets:union/2 produced terms equal to the native OTP results in all four cases. Only these four corpus functions were exercised.

## Reproduction

Run the [managed release procedure](../../../tools/Validation/Erlang.BeamCorpus/README.md#windows-release-to-c) in a clean directory. For the baseline, use a separate checkout of the base with only the tools/Validation/Erlang.BeamCorpus changes applied. The final driver also retains the assemblies. The baseline used two jobs. A three-job attempt was interrupted after 698 observations and excluded. The new five-job run used a fresh directory and no previous outputs. The exact driver commands after preparation are below. Set the four path variables to the release installation, validation project, compiled driver DLL and fresh run directory.

```powershell
$env:ERLANG_CORPUS_CSHARP = '1'
$env:ERLANG_BEAM_CORPUS_PROGRESS = '1'
dotnet $driver $otp "$dir/report.json" "$dir/public-key" "$dir/headers" --modules-file "$dir/queue.txt" --jobs 5
py -3 $b/verify-managed.py $dir
dotnet $driver --load-managed $dir
py -3 $b/verify-loading.py $dir $otp
```

The compiler DLL used for the five-job run matched the normal Release build with analyzers (SHA-256 bf59ab34ae169f77af2b52e05fe83b5dce42cab50ead49b3c85801631d0fc563). Source path metadata and build settings affect hashes. Recreating the translated passes produced 7,191 functions from 85 modules. The changed erl_pp file matched byte for byte after formatting. The full formatting comparison was interrupted.

## Independent regression checks

The installed CLI and consumer used freshly packed Erlang.Net.Tool and Erlang.Net.CSharp 0.1.0. P0 test-cli-files.ps1 ran with diagnostic redirection through files because the shell could not open a pipe, and the consumer commands used the SDK selection directory. All six values matched (41, 42, 43, 44, 45 and {atom,1,foo}). Missing include, unavailable transform, basename mismatch and unbound variable were rejected without output.

[P1 results](table.md) use [run.py and table.py](../../../tools/Validation/differential/README.md) with the added qualified fixture. C# matched 27 of 30 including ready, denied and qualified. The differential command returned 1. Two port cases returned eacces instead of einval (channel and bundle). tinyapp failed to resolve application:load. The [include controls](includes.json) also retain the existing difference for ambiguous library directories. No full runtime parity or hosted CI claim.

The loader initializes each Definition separately. Direct invocation avoids collisions with built-in modules. An exploratory registration attempt found duplicate keys for queue and ordsets. No bulk registration or NIF initialization claim.
