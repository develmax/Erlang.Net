# Part 2608 — Standard-stack C# loading and P1

The [per-file report](results.csv) covers the pinned Windows OTP 29.1.1 manifest. All 1,366 input paths resolved. The compiler generated 1,366 nonempty C# files, Roslyn emitted 1,366 independent DLLs and the loader initialized 1,366 generated Definition properties. No stack size override was set. The loader uses collectible contexts and reads the property directly, without a custom worker. This tests individual assemblies. It does not install all modules together or run every exported function.

The [previous run](../part-2607/README.md) needed a larger stack for unicode_util. Array generation now moves large AST arrays into private builders that assign the original elements in order, in groups targeting 32,768 expression characters. The unicode_util output contains 508 fill methods. The metadata fingerprint still uses its original representation. The source compiler's own pre-existing worker is independent of the CLR loader.

## Evidence

The [original P1 set](table.md) matched native OTP for all 30 C# cases using fresh local packages. The [raw report](report.json) retains the other backends. The aggregate command exited 1 because absent failed on BEAM-on-.NET and mismatch was accepted by the BEAM compiler. No scenario or expected value was removed. P0 also passed six value and four rejection checks using test-cli-files.ps1 with local paths, file-based diagnostic capture and SDK 10.0.404.

Windows pipe setup failures now follow the general driver error in OTP 29.1.1 erts/emulator/sys/win32/sys.c. Process launch failures retain separate error mapping. Both channel and bundle observed einval in this environment. Successful port communication was not demonstrated.

For source hosts, application lifecycle calls now use a local controller for in-memory specifications and temporary applications. The master starts the callback, tracks the root, requests shutdown and passes state to stop/1. Existing environment exports are preserved. This does not implement release boot, distributed control or restart policies. The independent lifecycle test matched OTP with default registration and explicit managed application selection. A separate 6,000-clause generated function matched OTP at three positions.

## Reproduce

Use a clean output directory, the pinned installation and OTP repository, and fresh CLI and consumer packages. Follow the [corpus instructions](../../../tools/Validation/Erlang.BeamCorpus/README.md#windows-release-to-c) and the [P1 instructions](../../../tools/Validation/differential/README.md). The local SDK override was in ignored artifacts. The release pin was unchanged.

```powershell
$b = "tools/Validation/Erlang.BeamCorpus"
& "$b/Test-Managed.ps1" -Installation $otp -OtpRepository $repo -Work $dir -Jobs 3
dotnet "$b/bin/Release/net10.0/Erlang.BeamCorpus.dll" --load-managed $dir
py -3 "$b/verify-loading.py" $dir $otp
py -3 tools/Validation/differential/run.py "$otp/bin/erl.exe" $cli $feed
py -3 tools/Validation/differential/table.py "$run/report.json"
py -3 tools/Validation/differential/controls/run.py "$otp/bin/erl.exe" $cli $feed
```

The full run used the release preparation and driver commands individually. Inputs passed all 1,366 image, 265 source and 29 generated header checks. The output hashes identify this run and include path-dependent metadata. Direct execution matched native OTP for queue:reverse/1, gb_trees:lookup/2, gb_sets:is_element/2 and ordsets:union/2. The final duplicate-load correction touched the runtime controller only. P1 and the independent controls used the corrected packages.
The same 1,366 DLLs were initialized again with the final Release runtime. Both initialization logs had SHA-256 347a8df21f7aef63fe196acea49976c7db7143e87b61d26caece7c67c899c509 and all four sample calls matched again.
