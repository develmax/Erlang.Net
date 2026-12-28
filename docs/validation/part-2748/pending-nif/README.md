# Calling load_nif while an on_load ticket is pending

The negative probe uses [the target](pending_name_target.erl) in two generations and the [same caller](pending_name_probe.erl) on both systems. An ordinary, freshly compiled BEAM file occupies the parent of the requested filename. No library can be present underneath it. No dynamic initializer, driver callback or valid upgrade image is exercised. Use a fresh directory on Windows, the pinned OTP 29.2.1 and .NET 10.0.11.

```powershell
py -3 -B docs/validation/part-2748/pending-nif/run.py $sdk $escript $mixedRelease $newOutput
```

[OTP's erts_load_nif](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_nif.c) identifies the caller, refuses old code, and selects the pending module when one exists. A current image may keep supplying the public function until the publication decision. The source frame and the binding target therefore need separate identity checks and lifetimes.

[The admission coordinator](../../../../src/Runtime/Erlang.Runtime.Core/Modules/ModuleRegistry.NifAdmission.cs) keeps checking the caller owner and the exact pending ticket, sources and descriptors under code modification permission. The public path acquires the binding and a lease for the target while the invoking source retains its own lease. An internal exact-image reservation still refuses to redirect. After an on_load function returns, a current caller can use the still-pending ticket until publication or retirement. The [host checks](../../../../tests/Erlang.Tests/Runtime/Native/Nif/Loading/NifAdmissionHostChecks.cs) cover an invalid owner, an abandoned reservation, isolation of the current image and rejection of another load against a bound pending image. They use a managed test owner.

[Development results](development.json) identify the binaries and the failed older behavior. The prior public call threw PendingCurrentAmbiguous. A first corrected comparison found that filename:join lowercased the drive letter in the OTP caller. This changed four bytes of error text. The script now passes exactly the supplied filename on both sides. The whole ETF byte comparison remains mandatory.

With one or two normal reference schedulers, each commit and discard run observes four phases, before staging, while staged, after the callback and after the decision. Each phase checks the active marker twice, two identical complete open errors and a bad argument. All four runs reproduced all four complete results. [Ten focused tests](host.json) passed. This evidence covers failed opens and generation selection only. Cross-generation native upgrades, vetoes, resource migrations and real unload callbacks still require separate validation.
