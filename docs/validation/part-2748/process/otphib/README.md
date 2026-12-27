# Original OTP hibernation test bodies

The runner checks out the bytes of [`erts/emulator/test/hibernate_SUITE.erl`](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/test/hibernate_SUITE.erl) with `git show` from the pinned reference tree. The exact SHA-256 must be `B3293969160589C17AC38C22506EE5514F451F462A7FBF3ACAD1D66CF59FF537`. A local OTP 29.2.1 compiler builds that unchanged source once per run. Each chosen case then runs as a direct function call with an empty config in a fresh reference VM and a fresh .NET process. The full Common Test harness and its suite hooks are outside this probe.

The .NET side deliberately uses the BEAM image of the unedited suite. Selection records include the active assembly identities, all image hashes, explicit managed dependencies and original module choices. The no-heap case includes the real `erts_debug` image. The output cases use the real `io` and `net_kernel` images with their cycle declared explicitly. The separate process runs with an empty PATH and stores stdout, stderr and the exact result term for each case. Output and stack paths remain in the logs. Exact equality here concerns the original assertions and final return value.

Run with a mixed Release assembly set that includes `Erlang.Runtime.Beam.dll` and `Erlang.Otp.Stdlib.dll`. The probe checks each copied assembly against that source set. A successful mixed output from [the controlled hibernation probe](../prochib/README.md) can supply those assemblies.

```powershell
$oracle = (Get-Item $escript).Directory.Parent.FullName
$assemblies = Join-Path $controlled 'mixed/bin/Probe/release'
py -3 "$modules/otphib/run.py" $hostPath $oracle $otpSource $assemblies
py -3 "$modules/otphib/run.py" $hostPath $oracle $otpSource $assemblies --case min_heap_size
```

At the `hiblazy` checkpoint all five default cases matched on OTP 29.2.1 and the mixed Release build at one scheduler and one logical .NET worker. `messages_in_queue`, `bad_args` and `undefined_mfa` returned `ok`. `wake_up_and_bif_trap` and `no_heap` returned `true`. The initial output probe omitted the net_kernel image and reached `undef` at `net_kernel:dflag_unicode_io/1`. Adding that module also required its dependency on `io:format/2` to be explicit. Both failures remain in the original probe logs.

The separate `min_heap_size` case reached `badarg` at `erlang:trace(new,true,[call])` on the .NET side, before its first hibernation. Its OTP reference returned `ok`. The remaining cases require separate evaluation, including the heavy dirty scheduler case and `hibernate/0`. No result here establishes a fully managed test suite.
