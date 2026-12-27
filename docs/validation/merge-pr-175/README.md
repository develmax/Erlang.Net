# Integration of the managed OTP contracts with main

[PR 175](https://github.com/develmax/Erlang.Net/pull/175) targets `main`. The first parent is [Part 2746](https://github.com/develmax/Erlang.Net/commit/e458f36ce892796971d09b34d67e778742c9bc81) and the second parent is [main after the embedding examples](https://github.com/develmax/Erlang.Net/commit/3f59e3890b6fe0e9a06315b6a41ffa6d06175837). These are local Windows x64 checks with SDK 10.0.400 and runtime 10.0.11. The compatibility reference remains OTP 29.2.1.

## Integration decisions

The runtime keeps the opt-in managed-only policy, the three scheduler choices and their seed. The inline compiler, source maps and host integration remain available. The [changelog index](../../../CHANGELOG.md) preserves both versions of volume 0222. The managed validation records for Parts 2700 to 2702 link to the parallel main records for [inline Erlang](../part-2700/main.md), [the editor integration](../part-2701/main.md) and [examples](../part-2702/main.md). The two sets describe different work.

The [first inspection](development.json) found six MFA and four native evidence references to reconcile. One of thirteen focused plans passed before the refresh. The resource check reported 130 failures. Some required paths were outside the initial sparse checkout. The integrated checks include those paths.

* The [changes](rebound.json) cover 19 active plans, the [child monitor snapshot](monitor-current-source.json) and the resulting SHA-256 values in five workflows. In the plans and snapshot, 880 source bindings changed, including 126 newly listed partial-class files. The previous 46 stale sealed byte counts are recorded. The descriptor poll references were compared with the common ancestor. The prior monitor snapshot remains intact.
* The [raw byte checks](bindings.json) cover 5,123 MFA and 342 native rows. See the [native references](native-bindings.json), [13 focused plans](plans.json) and [4,929 resource dependencies](resource.json). A second run of [admission.py](admission.py) produced identical reports. These checks do not initialize a native image, execute a collector or establish full source membership.
* The [separate integration build](peripheral.json) checked the same product changes before the passive metadata refresh. All 20 selected tests, 13 hybrid checks and six embedding examples passed. The seven [scheduler runs](schedulers.json) used 12 checked assemblies from the catalog build. Both replay seeds retained their own winner and waitlist. The ledger retained its PID and closed at 1540 after the scheduler changes.

## Release catalog

The [development evidence](development.json) retains the initial four failures among 7,878 platform tests and the separate replays. The apparent HAMT protocol failure contains a timeout while capturing the stack result. In the two interleaved comparisons with Part 2746 the ETS test timed out twice on the integrated build under load, then passed twice with 324 exact comparisons each. The four-case replay still timed out in maps and proplists. That case subsequently passed twice on each build. Host load is a plausible contributor. These isolated retries do not count toward the catalog.

The [first complete run](initial.json) passed 10,790 of 10,794 tests. With the same assemblies and original deadlines, the entire replacement platform partition passed 7,878 of 7,878. The first terms and tooling partitions passed 1,697 and 1,219. The [verified union](full.json) covers 10,794 unique names once each. The [assembly and partition hashes](coverage.json) and [API page audit](api.json) describe the integrated result. Readiness compares it to [Part 2746](../part-2746/full.json).

## Reproduction

Run these commands at the integration commit from the repository root using a fresh output directory. Use the SDK and reference images recorded above and provision the test fixtures required by the repository. The examples consume the previously built Release dependencies. No package publication is involved.

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$sdk = (Get-Command dotnet -CommandType Application).Source
$env:DOTNET_ROOT = Split-Path $sdk
$env:DOTNET_DefaultStackSize = '2000000'
$work = "$pwd/artifacts/integration"
$suite = 'docs/validation/merge-pr-175'
$release = "$work/tests"
py -3 -B "$suite/admission.py" "$work/preflight"
& $sdk build tests/Erlang.Tests/Erlang.Tests.csproj -m:1 -c Release -p:UseSharedCompilation=false -p:NuGetAudit=false -o $release
& "$suite/schedulers.ps1" -DotNet $sdk -Release $release -Output "$work/scheduler-examples"
pwsh -NoProfile -File tests/Erlang.Hybrid.Tests/verify.ps1
& $sdk msbuild examples/Embedding/Verify.proj -m:1
py -3 -B docs/validation/part-2744/catalog.py $release $sdk "$work/regression"
& $sdk "$release/Erlang.Tool.dll" readiness docs "$work/regression/full.json" "$work/readiness"
node tools/Validation/check-api-documentation.cjs
```

Use [replay.py](replay.py) only when reproducing a failed whole partition on identical assemblies. Preserve the first run and diagnose each failure before replay. For the observed platform-only failure the commands were as follows.

```powershell
py -3 -B "$suite/replay.py" $release $sdk "$work/regression" "$work/retry" platform
py -3 -B "$suite/replay.py" $release $sdk "$work/regression" "$work/retry" combine
& $sdk "$release/Erlang.Tool.dll" readiness docs "$work/retry/full.json" "$work/readiness"
```

The replay requires an unchanged catalog digest, ordered partitions, the initial report hash, successful process exits for the selected reports and an exact disjoint union. A failed case cannot be patched into a group. The four isolated cases can be rerun with `dotnet exec --fx-version 10.0.11 <release>/Erlang.Tests.dll --case <name> --report <path>` using the full names under `initialPlatform.failed` in [development.json](development.json).

## Limits

No change to the 24 inherited acceptance gates or the 15 separately corrected behaviors. The [inventory](../../remaining-work/OTP_RUNTIME_INVENTORY.md) still has 2,034 direct C# registrations across 51 modules. This checkpoint does not certify a whole application, every scheduler interleaving, other operating systems or native upgrades. Remote workflow outcomes belong to the published commit. The local runs did not publish packages or exercise the live Visual Studio and VS Code interfaces.
