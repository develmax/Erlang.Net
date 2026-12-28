# Disk services, safe kernel startup and initializer replay

Use a clean checkout on Windows, PowerShell 7.2 or later and the SDK selected by `global.json` (10.0.400).
The runner compiles the checked-in test methods against the supplied Release assemblies in a new directory.
It does not rebuild the runtime. Each invocation requires a new work directory below an existing local directory.
The commands below assume the checkout is the current directory. Set the environment variables to absolute paths
to the pinned Windows OTP distribution, a built Release directory and the six physically stripped assemblies.

## Linked Release and fresh OTP captures

```powershell
$run = './docs/validation/part-2750/services/Replay.ps1'
$work = [IO.Directory]::CreateDirectory("artifacts/services-$([guid]::NewGuid())").FullName
& $run -Root . -Release $env:ERLANG_NET_RELEASE -OtpRoot $env:OTP_ROOT -Work "$work/linked"
```

The Release directory must contain all six libraries listed below and `Erlang.Runtime.Beam.dll`.
Pass `-DotNet` for an explicit path to the SDK host. Optional `-OtpCheckout` verifies the local
`OTP-29.2.1` Git tag resolves to `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`.
No Git checkout of OTP is required for the ordinary replay. `Pins.json` records SHA-256 values
for the retained source files and the scripts (CRLF normalized to LF), installed executables, kernel.app,
original images and test packets. Verify the provenance of the installed SDK and OTP release before use.

The runner starts six separate single-scheduler instances of the pinned OTP 29.2.1 escript executable.
Each runs in an empty directory. Fresh ETF packets must match both the recorded digests and every byte
of the checked-in fixtures. The private controller source changes one module declaration, 33 module atoms
and 31 table atoms. Its transformation is reversed and checked before compilation. Both controller
harnesses request the server state after the controlled client exits. The controller sends its reply
before rolling back a declined load. Waiting for the callback to finish makes the following ETS read
observe that rollback. The initializer capture preserves all 146 functions and adds one private wrapper
for empty-state requests. Neither script replaces the running application controller or initializer.

## Separate physically stripped replay

Use an existing stripped build with the original projects, engine and pinned resources excluded.
The input directory must contain only the following six DLLs, with no BEAM images.

- `Erlang.Runtime.dll`
- `Erlang.Terms.dll`
- `Erlang.Serialization.dll`
- `Erlang.Beam.Format.dll`
- `Erlang.Otp.Stdlib.dll`
- `Erlang.Otp.Kernel.dll`

```powershell
$run = './docs/validation/part-2750/services/Replay.ps1'
$work = [IO.Directory]::CreateDirectory("artifacts/services-$([guid]::NewGuid())").FullName
& $run -Root . -Stripped $env:ERLANG_NET_STRIPPED -Work "$work/stripped"
```

This route reads the six pinned ETF fixtures from the checkout. It invokes no OTP program and embeds no
original images. The replay process has an empty PATH. It checks physical assembly locations, loaded
resources and the absence of the engine and BEAM images before and after the test methods run.
The six-assembly check is evidence about the supplied binaries. Preserve their stripped build logs separately.

## Expected observations

| Contract | Managed and stripped | Original modules on .NET |
| --- | --- | --- |
| Wrap reader and monitored clients | 186 observations in 23 groups | Same, four disk modules |
| Disk service | 309 observations in 14 groups, 20 closed files | Same, five disk modules |
| Safe supervisor and environment | 96 environment, 69 controller and 53 owner observations | 53 owner observations, five disk modules |
| Initializer | Startup and provider boundary checks | Nine requests over raw messages and nine via original wrappers, four bounded calls, one mixed controller startup |

The original initializer route explicitly admits registry imports. Its two import lists are saved under
`Beam/`. Empty embedded arguments differ from the flags passed by an ordinary launcher. The four calls keep
the 700 ms response deadline. The original disk routes use explicit dependencies. No result here establishes
complete kernel or application-controller coverage, every failure stack, or upstream Common Test completion.

A successful command writes `result.json` with assembly identities and route names. The work directory
retains the generated packets, per-process stdout and stderr, build log and runner. A missing result or
nonzero exit requires investigation. Reuse the original work directory for inspection only.
