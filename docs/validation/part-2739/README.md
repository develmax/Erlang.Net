# Part 2739 - Collection scratch storage and phase timings

A synchronous collection checks out a workspace from a single thread-local slot. Rent detaches the slot so nested collections cannot borrow the same sets or moves. Dispose clears the two hash sets and the move list before returning the slot, including cancellation paths. If any capacity exceeds 20,000 entries the workspace is dropped. Retaining backing arrays trades idle memory per collecting thread for fewer repeated allocations. The collector still allocates destination buffers and per-plan metadata. No process heap owns the cache.

The slab census now records total and live allocation words together. The capacity floor includes non-term reservations and managed stack words. Major compaction reuses the census, avoiding another traversal over every allocation. The guest limit, generation rules and reference identity checks remain unchanged.

## Phase probe

[profile.py](profile.py) generates a temporary copy of the collection method with stopwatch reads. The timestamps cover set preparation and root tracing, auxiliary roots and dead accounting, evacuation planning including buffer allocation, dead release and evacuation commit. The probe excludes cleanup and final statistics. Rows contain frequency and five tick deltas. The first four of each 25 rows are warmups. For [before](before.txt) use Part 2738 and for [after](after.txt) use this runtime. At 10,000 cells with churn the five medians in microseconds were 997, 318, 983, 8, 366 before and 986, 404, 693, 6, 385 after. Single instrumented runs are diagnostic only.

Run from the checkout root after building dependencies. The profile build uses a temporary MSBuild target and shares intermediate files. Use a separate copy of the Release test output and rebuild the normal project afterward.

```powershell
py -3 docs/validation/part-2739/profile.py artifacts/profile-2739
Copy-Item artifacts/profile-2739/out/Erlang.Runtime.dll $profileTestCopy
py -3 docs/validation/part-2735/run.py $profileTestCopy $dotnet --scale
dotnet build src/Runtime/Erlang.Runtime.Core -c Release -f net10.0 -t:Rebuild
```

## Uninstrumented runs

Builds 54, 55 and 56 represent Parts 2737, 2738 and 2739 respectively. The table shows medians of three interleaved run medians for 10,000 cons cells in microseconds. Churn drops a two-field tuple before collection. Every timed collection in these rows moved the head slab.

| Warmups / samples | Live before | Live after | Churn before | Churn after |
|---|---:|---:|---:|---:|
| [4 / 21](isolated.txt) | 3270.5 | 3316.1 | 5375.2 | 5628.3 |
| [50 / 201](steady.txt) | 2032.6 | 2569.8 | 1540.2 | 1225.6 |
| [300 / 201, churn first](reverse.txt) | 1486.2 | 1325.8 | 1545.0 | 1180.4 |

The last series changes both warmup count and workload order. It cannot establish which factor explains the difference. Timings do not show a uniform improvement. Median current-thread allocated bytes per churn collection in that series fell from 642,425 to 73,960. The earlier Part 2737 churn median with 50 warmups was 1424.3 microseconds. RSS and retained memory across many threads were not measured.

## Reproduction and validation

Use the uninstrumented Release test directory, a .NET 10 host and OTP 29.2.1 escript with erlc beside it on Windows x64.

```powershell
foreach ($mode in 'scratch','steady','reverse') {
    py -3 docs/validation/part-2739/run.py $release $dotnet $mode
}
py -3 docs/validation/part-2735/run.py $release $dotnet --scale
py -3 docs/validation/part-2738/run.py $release $dotnet
py -3 docs/validation/part-2734/run.py $release $dotnet $escript
py -3 docs/validation/part-2735/run.py $release $dotnet $escript
py -3 docs/validation/part-2735/roots.py $release $dotnet $escript
foreach ($part in 2734,2731,2733) {
    py -3 docs/validation/part-$part/regression.py $release $dotnet
}
```

Release SDK 10.0.405 produced the same uninstrumented runtime bytes after the profile experiment. Scratch tests covered nested use, separate threads, cancellation cleanup, reuse and capacity rejection. The sharing, exact budget, 20 heap-limit and four BEAM root comparisons passed. The three fixed selections passed 196, 869 and 141 cases with 1,108 distinct names. Verified 2,284 source bindings and 191 evidence hashes. The full suite and other platforms were not rerun.
