# Part 2738 - Budget the planned copying destinations

The collector computes packed offsets and destination indices before creating native buffers. The word budget includes existing source capacity, each distinct replacement slab and any new promotion reserve. An empty replacement still counts when the source must be disposed after all its blocks move to another generation. Pinned sources stay in the initial capacity and do not request copies. A plan with no moves can release empty slabs even if the process is already over budget.

When the sum exceeds the available arena budget the collector drops the plan and sweeps in place. This does not change the separate guest kill and logging policy. The estimate is exact for native term cell capacities in this plan. It excludes arrays, CLR handles, allocator overhead and RSS. Managed planning still takes place when the budget is insufficient.

## Boundary tests

[Measurements](measurements.txt) on Windows x64 use the [Part 2737](../part-2737/README.md) graph. The old upper bound for major copying was 399,828 words. The new probe first creates holes without moving data, verifies all 3,000 addresses one word below the calculated peak, then checks relocation, payloads, aliasing, pinned addresses and capacity at the peak.

| Pinned slabs | Source words | Additional words | Total words |
|---:|---:|---:|---:|
| 0 | 199,914 | 99,957 | 299,871 |
| 214 | 199,914 | 75,026 | 274,940 |
| 858 | 199,914 | 0 | 199,914 |

The fully pinned case needs no copying at either limit. Two independent minor tests start with two 233-word slabs, one pinned. One replacement and one promotion reserve require 466 additional words. At 931 the source stays in place. At 932 the movable source is disposed and the promotion reserve is retained. The previous upper bound was 1,165. The empty-heap case tests release with zero additional budget.

## Reproduction

Use a Release test output directory, .NET 10 host and OTP 29.2.1 escript with erlc beside it. Run from the repository root.

```powershell
py -3 docs/validation/part-2738/run.py $release $dotnet
py -3 docs/validation/part-2734/run.py $release $dotnet $escript
py -3 docs/validation/part-2735/run.py $release $dotnet $escript
py -3 docs/validation/part-2735/roots.py $release $dotnet $escript
py -3 docs/validation/part-2735/run.py $release $dotnet --scale
foreach ($part in 2734,2731,2733) {
    py -3 "docs/validation/part-$part/regression.py" $release $dotnet
}
```

The Part 2737 probe assumes the historical full-arena threshold. Use the updated boundary probe above for this runtime.

## Validation

The Release build used SDK 10.0.405. The three selections passed 196, 869 and 141 tests, covering 1,108 distinct names. The sharing and relocation probe, 20 limit comparisons and four BEAM root cases passed. Source and evidence validation covered 2,283 source bindings and 191 evidence hashes. The full suite and other operating systems were not rerun.

[Concurrent measurements](scale.txt) and [measurements after regressions](isolated.txt) compare build 54 (Part 2737) to 55 (Part 2738) with the Part 2735 scale harness. Each row represents four warmups and 21 timed collections. At 10,000 cells after regressions, medians of three runs changed from 3,111.2 to 3,086.5 microseconds for live lists and from 4,012.3 to 4,260.7 for churn. Median managed bytes per collection fell from 731,479 to 642,832 and from 731,571 to 642,741 respectively. Every measured 10,000-cell collection moved the head slab. The concurrent run reversed the timing trends. These data support lower managed allocations on this workload but no general latency improvement.
