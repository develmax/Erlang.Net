# SOFS compatibility checks

Run from the repository root with .NET SDK 10.0.400 and an OTP 29.2.1 installation. Keep the repository's original stdlib source and images in place. The oracle is required only for capturing fixtures and compiling the upstream test module.

```powershell
$run = 'artifacts/sofs'
$tool = 'tools/Validation/Erlang.SofsCompatibility'
$otp = '../otp'
$vendor = 'src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp'
$runner = "$tool/bin/Release/net10.0/Erlang.SofsCompatibility.dll"
dotnet build $tool -m:1 -c Release
escript "$tool/capture.escript" $run
dotnet $runner "$run/sofs.etf" Managed
dotnet $runner "$run/sofs.etf" Beam $vendor
git -C $otp show 'OTP-29.2.1:lib/stdlib/test/sofs_SUITE.erl' > "$run/sofs_SUITE.erl"
escript "$tool/suites.escript" $run
dotnet $runner "$run/sofs-suite.etf" Suite
```

Use PowerShell 7.4 or newer for byte-preserving redirection. The [snapshot runner](../../../docs/validation/part-2748/sofs/run.ps1) includes a separate build with the interpreter, pinned helper resources and BEAM files excluded. It clears PATH and Erlang settings for the isolated replay. The core runtime still uses its metadata reader. The runner records individual suite and host checks, module identities, imports, exports and digests. Its optional `-WithTests` switch includes the focused test host.

## Execution and evidence

- Managed selects sofs with an explicit digraph dependency. Digraph requires erlang, ets, lists and queue. Each of those modules must be selected. The strict guard is active before startup and checked again after the worker processes finish.
- The separate original replay selects BEAM for sofs, digraph, lists and queue. It uses the shared erlang and ETS implementations. The selected image hash must match the OTP installation. Both replays check every exported non-metadata MFA, the registered owner and coverage of the captured inputs.
- Values use exact Erlang equality. Numeric representative choice, type inference, sorted external terms, disjointness, duplicate keys, nested sets, join results, family transformations and callback order are observable. The callback log includes the type and numbered tuple probes required by external functions.
- For new graph values, the replay compares sorted vertices, outgoing neighbour lists, edges including IDs and labels, and graph properties excluding memory. Table identities are local to each runtime. Each graph input or result is deleted in the creating actor. The sorted ETS table list must match its previous state, including after an acyclicity failure.
- Exception checks use class, reason, original function names, arguments versus arity, line metadata and library continuations. Both sides request a backtrace depth of 32. Local function identities become arities inside exception terms. Frames from the escript and test harness are omitted.
- The upstream suite is a separate mixed run. An unmodified, digest-checked sofs_SUITE runs as a BEAM fixture against selected Managed modules. Both groups run with their ordinary empty configuration on OTP and Erlang.Net. Common Test hooks and the standalone documentation test are outside the two groups.
- Allocation and peak working set are process measurements including the runner. They are separate from guest heap accounting. Passing these checks provides evidence only for the exercised contracts.
