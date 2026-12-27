# Collection across list callbacks

The existing `erlang-data-iolist-deep` regression constructs 5,000 nested lists with `lists:foldl/3`. It requires all four iolist operations to complete and return their exact values. A focused mixed run took 18,411 ms before reporting the same timeout as the larger catalog. The [initial trace](profile.json) sampled 12,787 allocations and 34,537 thread samples with no lost events. Detached copy frames, root discovery and local graph validation appeared on the path through `ListCallbackSourceExecution.Fold`. Repeating an entire detached copy of the growing prefix made the pass quadratic.

[OTP 29.2.1 lists.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/lists.erl) gives the next call to `foldl_1` just the latest callback result. [Fold](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Collections/Lists/ListCallbackSourceExecution.cs) now selects the normal guest return slot in [OrdsetFullTrace](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Collections/Ordsets/OrdsetFullTrace.cs). The callee publishes its result while its frame owns it. The caller holds the slot until the next argument frame owns the accumulator. Other callbacks can retain several earlier results. Their existing detached return path, error reconstruction and arity checks remain in place.

## Evidence

The [OTP control](fold.escript) ran on ERTS 17.1.4 with one and two normal schedulers. All four calls returned `done`. The [compiled cases](../../../../tools/Validation/Erlang.Differential/ErlangDataCases.cs) run the same expressions. Alongside the deep input, they collect inside and after a list fold, retain binary slices through a fold and retain multiple map results across collections. All [eleven mixed controls](controls.json) passed. The unprofiled deep input completed in 3,173 ms with the original deadline.

| Fresh isolated process | Result | Test ms with sampling | Observed allocation tick bytes | Allocation ticks | Lost events |
| --- | --- | ---: | ---: | ---: | ---: |
| Detached accumulator | Timeout | 22,171 | 3,811,443,840 | 34,042 | 0 |
| Rooted accumulator | Passed | 5,763 | 211,003,544 | 1,911 | 0 |

[Profiles](profile.json) include exact DLL hashes, the process durations, per-session event windows, the top stack groups and raw trace digests. The runtime core is identical. The standard library, differential cases and tests were rebuilt. These are samples from different intervals under load. The earlier run timed out. They do not measure exact heap size, total allocation savings or a stable throughput ratio.

## Reproduction

Use the [integration builds](../INTEGRATION.md). Set `$escript` to the pinned OTP installation. The optional diagnostic collector uses the existing local Microsoft.Diagnostics.NETCore.Client 0.2.661903, TraceEvent 3.1.21 and logging abstractions 8.0.3 packages in the NuGet cache. It observes the child it starts. Raw events and symbols stay in the scratch directory. The production build has no dependency on the collector.

```powershell
$here = "$modules/collections"
foreach ($n in 1,2) {
    $env:ERL_FLAGS = "+S $n"
    & $escript "$here/fold.escript"
}
Remove-Item Env:ERL_FLAGS
$dest = "$work/fold"
New-Item -ItemType Directory "$dest/events" | Out-Null
Copy-Item "$here/RaceTrace.cs","$here/RaceTrace.csproj" $dest
& $sdk build "$dest/RaceTrace.csproj" -m:1 -c Release -p:UseSharedCompilation=false -o "$dest/bin2"
& $sdk "$dest/bin2/RaceTrace.dll" collect "$dest/events" $sdk exec --fx-version 10.0.11 "$work/tests/Erlang.Tests.dll" --case "oracle/compiled-module/erlang-data-iolist-deep" --report "$dest/case.json"
Get-Content "$dest/case.json","$dest/events/process.json","$dest/events/summary.json"
```

Inspect both the child report and its exit code. A successful collector exit indicates usable samples even when the child failed.
