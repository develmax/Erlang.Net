# Collections, calendar and ETS graphs

Windows x64, .NET SDK 10.0.400, runtime 10.0.11 and OTP 29.2.1 at `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`. The parent is [Part 2745](https://github.com/develmax/Erlang.Net/commit/9cf8cb174dd982c435916163b9640a5469f6914a).

## Integration evidence

The three component directories contain the original, isolated observations and explain how each oracle works. The integrated observations below use the combined sources. Calendar and graph tests read the Release directory used for the catalog. The isolated checks and collection harness rebuild their own outputs from those sources. Their assembly identities can differ. Counts refer to rows per route. The same row on two routes contributes one case to the underlying corpus.

| Modules | Non-metadata exports | Scope | Integrated observations |
| --- | ---: | --- | --- |
| [sets, dict, gb_sets, gb_trees, array](collections/README.md) | 167 | 7,061 rows with 1,212 exceptions, 112 upstream calls and 17 focused tests | [Original, managed and stripped](integrated/collections.json) |
| [calendar](calendar/README.md) | 36 | 564 stable plus 149 local rows per profile, 191 / 195 / 191 exceptions, 17 upstream functions | [Paired](integrated/calendar-run.json), [stripped](integrated/calendar-managed.json) |
| [digraph and digraph_utils](digraph/README.md) | 52 | 850 successes, 104 failures and 21 upstream functions, two mixed selections | [Four routes](integrated/graph-run.json), [stripped](integrated/graph-managed.json) |

The isolated paths check for missing original inputs, selected providers and managed-only execution. Graph handles, four lists with unspecified order, relative memory measurements and live clock observations use the contracts in the component notes. The graph test retains the full traversal order where the suite observes it. Registration, comparison coverage and standalone certification are tracked separately in the [inventory](../../remaining-work/OTP_RUNTIME_INVENTORY.md).

## Corrections below the libraries

[Compare the two Releases](runtime/results.json) against a single capture. On this Windows host 15 of 30 UTC and local conversions differed in the parent. The change follows the active Windows rule across equivalent years. This includes a summer date in Moscow for which applying historical adjustments moved the result by an hour. The probe covers the UTC conversion and both local conversion arities. It does not certify every jurisdiction or platform.

The old ETS implementation differed in 164 of 328 observations across 24 tables. Appending colliding key groups, retaining the position of replaced set objects and sharing the cursor traversal fixed the measured next, match, match_object, select and select_reverse cases. The original digraph_utils traversal suite had exposed the order difference even with the BEAM graph module selected. All 358 combined observations matched in the integrated Release.

## Performance and collection safety

The [first catalog](development.json) passed 10,792 of 10,793 cases. The two mixed graph routes exceeded the 15 second host limit together both in the catalog and in isolation. A cold EventPipe sample identified repeated literal-root capture and per-character owned construction in source file names. Decode the file runes once per code entry and materialize a fresh guest location from its identity-checked recipe. A second optimization reuses an empty literal capture for two-child construction only when the heap proves both operands eligible under the ownership lock. Unproven cases keep the complete capture path.

The [fresh process comparison](profile/results.json) used the same 80,587-byte fixture and checked the output at every replay. Each of four processes ran both uniform routes followed by two mixed pairs. Process order was earlier, current, current, earlier. The medians use the four mixed pairs per build. Median pair allocations dropped from 4,938,770,276 to 3,669,032,980 bytes and median elapsed time from 11,203.4 to 8,487.9 ms. Process CPU medians were 17,328.1 and 13,414.05 ms. These are measurements on one machine. The [ten focused cases](integrated/early.json) include a 10,089 ms mixed run. The permanent deadline is unchanged.

[19 memory controls](runtime/controls.json) cover real movement, escaped and stale values, literal owners, register capacity, binary ownership and frames. The first control harness build replaced its instrumented NIF backend and stopped at type loading. The next attempt lacked four register capacity images. The retained script keeps the required backend and builds the images with the original assembly flags. [Thirteen related runs](integrated/related.json) exercise process startup, copying, promotion, off-heap custody and termination races against the same product binaries.

## Final Release

All [10,794 cases](full.json) passed, including the mixed graph case with its original deadline. The [coverage report](coverage.json) records 7,878 platform, 1,697 term and 1,219 tooling tests with assembly hashes. The [binding checks](bindings.json) and [API verifier](api.json) passed. The catalog includes 25 new cases relative to the parent.

## Reproduction

Run from the repository root with the SDK from global.json, a matching Windows installation and a checkout containing the pinned OTP tag. Use new output directories. The optional last argument to each of the runtime comparison and performance scripts accepts a separate reference Release. The former used the parent. The latter used the first integrated candidate before the two optimizations.

```powershell
$sdk = (Resolve-Path artifacts/sdk400/dotnet.exe).Path
$reference = (Resolve-Path artifacts/otp2921).Path
$oracle = "$env:USERPROFILE/otp-review-1221/oracle"
$escript = "$oracle/bin/escript.exe"
$env:Path = "$(Split-Path $sdk);$env:Path"
$work = "$pwd/artifacts/p64-replay"
$release = "$work/tests"
$v = "docs/validation/part-2746"
$targets = "docs/validation/part-2745/managed/NoOriginal.targets"
& $sdk build tests/Erlang.Tests/Erlang.Tests.csproj -c Release -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false -o $release
py -3 "$v/runtime/run.py" $sdk $escript $release "$work/runtime"
py -3 "$v/runtime/controls.py" $sdk $release "$work/controls" $oracle
py -3 "$v/profile/measure.py" $sdk $release "$work/profile"
py -3 "$v/calendar/run.py" $release $sdk $oracle $reference
py -3 "$v/calendar/managed.py" $sdk $escript $targets
py -3 "$v/digraph/run.py" $release $sdk $oracle $reference
py -3 "$v/digraph/strip.py" "$work/graph-source-only"
py -3 "$v/digraph/managed.py" $sdk $escript $targets "$work/graph-source-only"
& "$v/collections/run.ps1" -OtpCheckout $reference -OracleBin "$oracle/bin" -DotNet $sdk -Output "$work/collections" -WithTests
py -3 docs/validation/part-2720/verify.py $escript $release $sdk
foreach ($part in 2731,2732,2733,2734,2735,2744) {
    py -3 "docs/validation/part-$part/run.py" $release $sdk $escript
}
py -3 docs/validation/part-2732/compound.py $release $sdk $escript
py -3 docs/validation/part-2735/roots.py $release $sdk $escript
py -3 docs/validation/part-2738/run.py $release $sdk
foreach ($part in 2741,2742,2743) {
    py -3 "docs/validation/part-$part/run.py" $release $sdk 16 128 $escript
}
py -3 docs/validation/part-2744/catalog.py $release $sdk "$work/regression"
```
