# Delayed DOWN handling

The unchanged OTP 29.2.1 `kernel_SUITE:refc/1` waits a fixed 100 ms after each
owner exits (lines 216 and 229) before it checks the scheduler flag. One early
.NET run during concurrent compilation raised `error:{badmatch,true}`. Its
original host stack identifies the suite entry but does not preserve the guest
source line. The specific cause of that observation remains unconfirmed.
The paired validation now records guest frames, service state, monitor list
and the wall time sample on any suite failure.

This separate case forces delayed cleanup by suspending the real `kernel_refc`
service. A monitor confirms that the sole owner has exited. With the service
still suspended, the resource stays active past the same 100 ms wait. After
resume the service drains, the resource is disabled and a further release
returns false. The result is `{true,false,false}` on OTP and on .NET with
all service modules managed. The driver is a BEAM test module. This shows
that a fixed delay cannot prove cleanup has finished. It does not identify
which assertion failed in the earlier run.

The unchanged upstream case passed in the clean paired validation and also in
separate .NET runs with one logical processor and with ReadyToRun and tiered
compilation disabled. Their outcomes do not supersede the initial failure.
This diagnostic neither replaces the official test nor retries a failed case.

Run from the repository root with the absolute path to this folder, the
OTP 29.2.1 bin directory and the repository SDK host.

```powershell
$root = $PWD.Path
$out = Join-Path $root ("artifacts/delay-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $out | Out-Null
$env:DOTNET_PROCESSOR_COUNT = "2"
& "$otp/erlc.exe" -o $out "$folder/refc_delay.erl"
& "$otp/erl.exe" +S 2:2 -pa $out -noshell -eval 'R=refc_delay:run(),io:format("~p~n",[R]),{true,false,false}=R,halt().'
& $hostPath build "$folder/Probe.csproj" -m:1 -c Release --artifacts-path "$out/build" "-p:RepositoryRoot=$root"
& $hostPath "$out/build/bin/Probe/release/Probe.dll" "$out/refc_delay.beam"
```
