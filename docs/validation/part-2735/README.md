# Part 2735 - Root tracing and copying space

## Collection

At a safe point TraceRoots walks the registered frames (including BEAM register and stack roots, lexical frames, imports, borrows, dictionary entries and on-heap messages). Pending off-heap messages remain independently owned until import. Minor collections also scan retained old blocks even when their owners have become unreachable. The iterative walk reads physical cells and record definitions, deduplicates by allocation identity and follows additional semantic edges for layouts such as maps, slices and closures. Literal storage and immediate leaves need no relocation. Resource binaries, native headers, magic references and writable storage retain their dedicated passes.

Fresh destinations reserve consecutive offsets. A major pass skips evacuation if there are no dead blocks or old reserve and every slab is packed and at least 80% occupied. This heuristic avoids copying dense live data. Address publication, borrowed roots and non-term reservations still restrict movement.

For a positive max_heap_size the public collection path subtracts reserved stack words, message fragments and shared binary words when charged. Before staging it checks whether the remaining budget covers twice the current arena capacity plus any new minor promotion reserve. This conservative bound may skip a feasible partial copy. If it fails, collection proceeds in place. The existing guest policy independently governs logging and termination. This bounds temporary term storage in words. It does not cap CLR allocations, OS resident memory, later imports or continued growth with kill=false.

## Reproduction

Use Windows x64, Release Erlang.Tests output, .NET 10 and the OTP 29.2.1 tools together in bin. From the repository root run the following with local paths in the three variables.

```powershell
py -3 docs/validation/part-2735/run.py $release $dotnet $escript
py -3 docs/validation/part-2735/roots.py $release $dotnet $escript
py -3 docs/validation/part-2735/run.py $release $dotnet --scale
```

[Limit observations](matrix.txt) matched OTP in 20 cases. With kill=true a 233-word arena survived at 466 words and failed at 465 on the major workload. The minor workload with a shared 67-cell list survived at 606 and failed at 605. The managed probe also checks alias identity and source buffer disposal. At 606, 607 and 698 it swept in place during the minor pass. At 699 it could stage two 233-word arenas plus 233 promotion words. These thresholds depend on the graph. The root probe runs one compiled BEAM on both engines and checks four results after major, minor and major collection with a saved tuple, captured pair, dictionary map and unread message in both queue modes.

## Measurements

[Raw observations](scale.txt) compare build 51 (Part 2734) with build 52 (this change). Each of three runs per build used four warmups followed by 21 full collections. Times below are medians of run medians. Bytes are medians of per-run mean current-thread managed allocations during collection. The moves column counts changes of the head slab. Churn drops a tuple before each timed collection.

| 10,000 cells | Before, us | After, us | Before, bytes | After, bytes | Head moves per run, both builds |
|---|---:|---:|---:|---:|---:|
| Live | 10862.8 | 2809.6 | 3617301 | 729139 | 21 |
| Churn | 6119.9 | 2356.6 | 3619970 | 729326 | 21 |

The dense 100-cell live case skipped all 21 moves. Timing varied under concurrent load. These are local microbenchmarks. They do not measure peak RSS or production throughput.

Repeat the [Part 2734 regressions](../part-2734/README.md) with the updated runtime. See [results](results.json) for coverage. Full-suite and cross-platform validation remain open, as do the 24 known differences.
